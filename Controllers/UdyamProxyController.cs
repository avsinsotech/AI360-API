using Microsoft.AspNetCore.Mvc;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using TushGptBackend.Models;

namespace TushGptBackend.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class UdyamProxyController : ControllerBase
    {
        private readonly HttpClient _httpClient;
        private readonly TushGptBackend.Data.AppDbContext _db;
        private readonly TushGptBackend.Services.CreditService _credit;
        private const string BaseUrl = "http://192.168.20.151:90";

        public UdyamProxyController(IHttpClientFactory httpClientFactory, TushGptBackend.Data.AppDbContext db, TushGptBackend.Services.CreditService credit)
        {
            _httpClient = httpClientFactory.CreateClient();
            _db = db;
            _credit = credit;
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/437.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/437.36");
        }

        [HttpGet("history")]
        public async Task<IActionResult> GetHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        {
            var userRole = HttpContext.Items["UserRole"]?.ToString();
            var userClientCode = HttpContext.Items["ClientCode"]?.ToString();

            var query = _db.VerifiedUdyams.AsQueryable();
            if (userRole != "SUPER_ADMIN")
            {
                if (string.IsNullOrEmpty(userClientCode)) return BadRequest(new { message = "ClientCode not found in token." });
                query = query.Where(a => a.ClientCode == userClientCode);
            }

            var total = await query.CountAsync();
            var items = await query
                .OrderByDescending(x => x.VerifiedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return Ok(new {
                items,
                total,
                page,
                pageSize,
                totalPages = (int)System.Math.Ceiling(total / (double)pageSize)
            });
        }

        [HttpPost("verify")]
        public async Task<IActionResult> VerifyUdyam([FromQuery] string udyam)
        {
            if (string.IsNullOrEmpty(udyam))
                return BadRequest("Udyam registration number is required.");

            var clientCode = HttpContext.Items["ClientCode"]?.ToString();

            // Check if already verified for this client
            var existing = await _db.VerifiedUdyams
                .FirstOrDefaultAsync(u => u.UdyamNo == udyam && u.ClientCode == clientCode);
            if (existing != null)
            {
                return StatusCode(409, new { message = "Warning: This Udyam number has already been successfully verified by your organization." });
            }

            // Credit deduction
            if (!string.IsNullOrEmpty(clientCode) && clientCode != "GLOBAL")
            {
                int? userId = null;
                if (int.TryParse(HttpContext.Items["UserId"]?.ToString(), out var uid)) userId = uid;
                var (success, _, msg) = await _credit.DeductCreditAsync(clientCode, "UDYAM", null, userId, HttpContext.Connection.RemoteIpAddress?.ToString());
                if (!success)
                    return StatusCode(402, new { message = msg });
            }

            try
            {
                var targetUrl = $"{BaseUrl}/ovd/FrmUdyam.aspx?UAdhar={udyam}&BankName={clientCode ?? "TushGPT"}&ClientId={clientCode ?? "TushGPT"}";
                Console.WriteLine($"[UDYAM DEBUG] Calling: {targetUrl}");
                
                var response = await _httpClient.GetAsync(targetUrl);
                var content = await response.Content.ReadAsStringAsync();

                Console.WriteLine($"[UDYAM DEBUG] HTTP Status: {response.StatusCode}");
                Console.WriteLine($"[UDYAM DEBUG] Response length: {content.Length}");
                if (content.Length > 0)
                    Console.WriteLine($"[UDYAM DEBUG] Response preview: {content.Substring(0, System.Math.Min(content.Length, 500))}");

                // If upstream returned error status, check if it's HTML (error page) vs JSON
                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[UDYAM DEBUG] External API returned HTTP {(int)response.StatusCode}");
                    return StatusCode(502, new { message = $"External Udyam API returned error ({(int)response.StatusCode}). The Udyam number may be invalid." });
                }

                // Determine true success — lenient: if valid JSON and no explicit failure, treat as success
                bool isSuccess = false;
                try {
                    var json = System.Text.Json.JsonDocument.Parse(content);
                    
                    // Check for explicit failure indicators
                    bool hasExplicitFailure = false;
                    if (json.RootElement.TryGetProperty("status", out var st)) {
                        var stVal = st.ToString().ToLower();
                        if (st.ValueKind == System.Text.Json.JsonValueKind.False || stVal == "false" || stVal == "failed" || stVal == "error") {
                            hasExplicitFailure = true;
                        }
                    }
                    if (json.RootElement.TryGetProperty("error", out _)) {
                        hasExplicitFailure = true;
                    }
                    
                    isSuccess = !hasExplicitFailure;
                    Console.WriteLine($"[UDYAM DEBUG] Valid JSON, hasExplicitFailure={hasExplicitFailure}, isSuccess={isSuccess}");
                } catch {
                    // Not valid JSON (HTML error page) → check if content has typical HTML markers
                    Console.WriteLine("[UDYAM DEBUG] Response is NOT valid JSON — treating as failure");
                    isSuccess = false;
                    if (content.Contains("<html", System.StringComparison.OrdinalIgnoreCase) || content.Contains("<!DOCTYPE", System.StringComparison.OrdinalIgnoreCase))
                    {
                        return StatusCode(502, new { message = "Udyam verification failed: Provider returned an error page. The Udyam number may be invalid." });
                    }
                }

                if (isSuccess)
                {
                    string extractedName = ExtractNameFromRaw(content);
                    Console.WriteLine($"[UDYAM DEBUG] Extracted name: {extractedName}");

                    var record = new VerifiedUdyam {
                        UdyamNo = udyam,
                        Name = extractedName,
                        VerifiedAt = System.DateTime.Now,
                        ClientCode = clientCode,
                        RawResponse = content
                    };
                    _db.VerifiedUdyams.Add(record);
                    await _db.SaveChangesAsync();
                    Console.WriteLine("[UDYAM DEBUG] Record saved to DB successfully");
                }

                return Content(content, "application/json");
            }
            catch (System.Exception ex)
            {
                Console.WriteLine($"[UDYAM DEBUG] Exception: {ex.Message}");
                return StatusCode(502, new { message = $"Proxy Error: {ex.Message}" });
            }
        }

        private string ExtractNameFromRaw(string content)
        {
            try {
                var json = System.Text.Json.JsonDocument.Parse(content);
                // Try common keys for enterprise/business name
                if (json.RootElement.TryGetProperty("enterprise_name", out var en)) return en.GetString() ?? "N/A";
                if (json.RootElement.TryGetProperty("name", out var nameProp)) return nameProp.GetString() ?? "N/A";
                if (json.RootElement.TryGetProperty("data", out var data)) {
                    if (data.TryGetProperty("enterprise_name", out var en2)) return en2.GetString() ?? "N/A";
                    if (data.TryGetProperty("name", out var fn)) return fn.GetString() ?? "N/A";
                    if (data.TryGetProperty("Name", out var fn2)) return fn2.GetString() ?? "N/A";
                }
            } catch { }
            return "N/A";
        }
    }
}
