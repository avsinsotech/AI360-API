using Microsoft.AspNetCore.Mvc;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;

namespace TushGptBackend.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class AadharProxyController : ControllerBase
    {
        private readonly HttpClient _httpClient;
        private readonly TushGptBackend.Data.AppDbContext _db;
        private readonly TushGptBackend.Services.CreditService _credit;
        private const string BaseUrl = "http://192.168.20.151:90";

        public AadharProxyController(IHttpClientFactory httpClientFactory, TushGptBackend.Data.AppDbContext db, TushGptBackend.Services.CreditService credit)
        {
            _httpClient = httpClientFactory.CreateClient();
            _db = db;
            _credit = credit;
            // Add browser-like User-Agent to avoid being blocked by the provider
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36");
        }
        [HttpGet("test")]
        public IActionResult Test()
        {
            return Ok(new { status = "active", time = System.DateTime.Now });
        }

        [HttpGet("history")]
        public async Task<IActionResult> GetHistory()
        {
            var userRole = HttpContext.Items["UserRole"]?.ToString();
            var userClientCode = HttpContext.Items["ClientCode"]?.ToString();

            var query = _db.VerifiedAadhars.AsQueryable();
            if (userRole != "SUPER_ADMIN")
            {
                if (string.IsNullOrEmpty(userClientCode)) return BadRequest(new { message = "ClientCode not found in token." });
                query = query.Where(a => a.ClientCode == userClientCode);
            }

            // Only return valid Aadhaar records (12-digit numeric AadhaarNo)
            var allRecords = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(query);
            var history = allRecords.Where(a => !string.IsNullOrEmpty(a.AadhaarNo) && System.Text.RegularExpressions.Regex.IsMatch(a.AadhaarNo.Trim(), @"^\d{12}$")).ToList();
            return Ok(history);
        }

        [HttpPost("save")]
        public async Task<IActionResult> SaveRecord([FromBody] Models.VerifiedAadhar record)
        {
            if (record == null) {
                return BadRequest("Invalid record data");
            }
            
            try 
            {
                var userRole = HttpContext.Items["UserRole"]?.ToString();
                var userClientCode = HttpContext.Items["ClientCode"]?.ToString();

                if (userRole != "SUPER_ADMIN")
                {
                    if (string.IsNullOrEmpty(userClientCode)) return Unauthorized("ClientCode missing from token.");
                    record.ClientCode = userClientCode;
                }
                else if (string.IsNullOrEmpty(record.ClientCode))
                {
                    record.ClientCode = userClientCode;
                }

                record.VerifiedAt = System.DateTime.Now;
                _db.VerifiedAadhars.Add(record);
                await _db.SaveChangesAsync();
                return Ok(record);
            }
            catch (System.Exception ex)
            {
                return StatusCode(500, $"Database Error: {ex.Message}");
            }
        }

        [HttpGet("send-otp")]
        public async Task<IActionResult> SendOtp([FromQuery] string adharNo)
        {
            if (string.IsNullOrEmpty(adharNo))
                return BadRequest("Aadhaar number is required.");

            try
            {
                var targetUrl = $"{BaseUrl}/OVD_L/Frm.aspx?adharNo={adharNo}";
                var response = await _httpClient.GetAsync(targetUrl);
                var content = await response.Content.ReadAsStringAsync();
                
                return Content(content, response.Content.Headers.ContentType?.ToString() ?? "application/json");
            }
            catch (System.Exception ex)
            {
                return StatusCode(502, $"Proxy Error: {ex.Message}");
            }
        }

        [HttpGet("verify-otp")]
        public async Task<IActionResult> VerifyOtp()
        {
            // Credit deduction logic... (kept existing codes)
            var clientCode = HttpContext.Items["ClientCode"]?.ToString();
            if (!string.IsNullOrEmpty(clientCode) && clientCode != "GLOBAL")
            {
                int? userId = null;
                if (int.TryParse(HttpContext.Items["UserId"]?.ToString(), out var uid)) userId = uid;
                var (success, _, msg) = await _credit.DeductCreditAsync(clientCode, "AADHAAR", null, userId, HttpContext.Connection.RemoteIpAddress?.ToString());
                if (!success)
                    return StatusCode(402, new { message = msg });
            }

            var queryString = Request.QueryString.Value;
            try
            {
                var targetUrl = $"{BaseUrl}/OVD/FrmVerifyOTP.aspx{queryString}";
                var response = await _httpClient.GetAsync(targetUrl);
                var content = await response.Content.ReadAsStringAsync();

                return Content(content, response.Content.Headers.ContentType?.ToString() ?? "application/json");
            }
            catch (System.Exception ex)
            {
                return StatusCode(502, $"Proxy Error: {ex.Message}");
            }
        }

        [HttpGet("check-pan-match")]
        public async Task<IActionResult> CheckPanMatch([FromQuery] string? pan, [FromQuery] string name)
        {
            if (string.IsNullOrEmpty(name)) return BadRequest("Name is required.");

            var clientCode = HttpContext.Items["ClientCode"]?.ToString();
            
            // Normalize incoming Aadhaar name
            string n1 = name.Trim().ToLower().Replace("  ", " ");
            Models.VerifiedPan? existingPan = null;

            if (!string.IsNullOrEmpty(pan)) {
                // Try specific PAN match first
                existingPan = await _db.VerifiedPans
                    .Where(p => p.PanNo == pan)
                    .OrderByDescending(p => p.VerifiedAt)
                    .FirstOrDefaultAsync();
            }

            if (existingPan == null) {
                // Fallback: Search by NAME ONLY across the table
                var candidates = await _db.VerifiedPans.OrderByDescending(p => p.VerifiedAt).ToListAsync();
                var parts1 = n1.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);

                foreach(var p in candidates) {
                    string n2 = p.Name.Trim().ToLower().Replace("  ", " ");
                    bool isMatch = n1 == n2;

                    if (isMatch) {
                        existingPan = p;
                        break;
                    }
                }
            }

            if (existingPan == null) return Ok(new { isMatch = false, message = "No matching PAN record found in history for this name." });

            return Ok(new { isMatch = true, panNo = existingPan.PanNo, matchedName = existingPan.Name });
        }
    }
}
