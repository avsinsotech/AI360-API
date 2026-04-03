using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TushGptBackend.Data;
using TushGptBackend.Models;
using TushGptBackend.Models.RocketPay;
using System.Linq;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;
using System.Threading.Tasks;

namespace TushGptBackend.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class SearchController : ControllerBase
    {
        private readonly AppDbContext _context;

        public SearchController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GlobalSearch([FromQuery] string q)
        {
            if (string.IsNullOrWhiteSpace(q) || q.Length < 2)
            {
                return Ok(new List<object>());
            }

            var userRole = HttpContext.Items["UserRole"]?.ToString();
            var userClientCode = HttpContext.Items["ClientCode"]?.ToString();
            var query = q.ToLower();

            var results = new List<object>();

            // 1. Aadhaar
            var aadharQuery = _context.VerifiedAadhars.AsQueryable();
            if (userRole != "SUPER_ADMIN") aadharQuery = aadharQuery.Where(a => a.ClientCode == userClientCode);
            var aadharResults = await aadharQuery
                .Where(a => a.Name.ToLower().Contains(query) || a.AadhaarNo.Contains(query))
                .Take(5)
                .Select(a => new { id = a.Id, title = a.Name, subtitle = a.AadhaarNo, type = "Aadhaar", link = "/verification/aadhar" })
                .ToListAsync();
            results.AddRange(aadharResults);

            // 2. PAN
            var panQuery = _context.VerifiedPans.AsQueryable();
            if (userRole != "SUPER_ADMIN") panQuery = panQuery.Where(p => p.ClientCode == userClientCode);
            var panResults = await panQuery
                .Where(p => p.Name.ToLower().Contains(query) || p.PanNo.ToLower().Contains(query))
                .Take(5)
                .Select(p => new { id = p.Id, title = p.Name, subtitle = p.PanNo, type = "PAN", link = "/verification/pan" })
                .ToListAsync();
            results.AddRange(panResults);

            // 3. Udyam
            var udyamQuery = _context.VerifiedUdyams.AsQueryable();
            if (userRole != "SUPER_ADMIN") udyamQuery = udyamQuery.Where(u => u.ClientCode == userClientCode);
            var udyamResults = await udyamQuery
                .Where(u => u.Name.ToLower().Contains(query) || u.UdyamNo.ToLower().Contains(query))
                .Take(5)
                .Select(u => new { id = u.Id, title = u.Name, subtitle = u.UdyamNo, type = "Udyam", link = "/verification/udyam" })
                .ToListAsync();
            results.AddRange(udyamResults);

            // 4. GST
            var gstQuery = _context.VerifiedGsts.AsQueryable();
            if (userRole != "SUPER_ADMIN") gstQuery = gstQuery.Where(g => g.ClientCode == userClientCode);
            var gstResults = await gstQuery
                .Where(g => g.Name.ToLower().Contains(query) || g.Gstin.ToLower().Contains(query))
                .Take(5)
                .Select(g => new { id = g.Id, title = g.Name, subtitle = g.Gstin, type = "GST", link = "/verification/gst" })
                .ToListAsync();
            results.AddRange(gstResults);

            // 5. Membership Applications (Saarthi)
            var memberQuery = _context.MembershipApplications.AsQueryable();
            if (userRole != "SUPER_ADMIN") memberQuery = memberQuery.Where(m => m.ClientCode == userClientCode);
            var memberResults = await memberQuery
                .Where(m => m.FullName.ToLower().Contains(query) || m.MembershipNo.ToLower().Contains(query))
                .Take(5)
                .Select(m => new { id = m.Id, title = m.FullName, subtitle = m.MembershipNo, type = "Membership", link = "/saarthi" })
                .ToListAsync();
            results.AddRange(memberResults);

            // 6. AI Reports
            var reportQuery = _context.Reports.AsQueryable();
            if (userRole != "SUPER_ADMIN") reportQuery = reportQuery.Where(r => r.ClientCode == userClientCode);
            var reportResults = await reportQuery
                .Where(r => r.MemberName.ToLower().Contains(query) || r.AppId.ToLower().Contains(query))
                .Take(5)
                .Select(r => new { id = r.Id, title = r.MemberName, subtitle = r.AppId, type = "Report", link = "/saarthi/report" })
                .ToListAsync();
            results.AddRange(reportResults);

            // 7. Mandates
            var mandateQuery = _context.RocketPayMandates.Include(m => m.Payer).AsQueryable();
            if (userRole != "SUPER_ADMIN") mandateQuery = mandateQuery.Where(m => m.ClientCode == userClientCode);
            var mandateResults = await mandateQuery
                .Where(m => m.Id.ToLower().Contains(query) || (m.Payer != null && m.Payer.Name.ToLower().Contains(query)))
                .Take(5)
                .Select(m => new { id = m.Id, title = m.Payer != null ? m.Payer.Name : "Mandate", subtitle = m.Id, type = "Mandate", link = $"/rocketpay/mandates/{m.Id}" })
                .ToListAsync();
            results.AddRange(mandateResults);

            return Ok(results);
        }
    }
}
