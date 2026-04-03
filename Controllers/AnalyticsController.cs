using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TushGptBackend.Data;
using TushGptBackend.Models;
using System.Linq;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;
using System;
using System.Threading.Tasks;

namespace TushGptBackend.Controllers
{
    public class RecentApplicationDto
    {
        public int Id { get; set; }
        public string ApplicationNo { get; set; } = string.Empty;
        public string ApplicantName { get; set; } = string.Empty;
        public string LoanType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Status { get; set; } = "DRAFT";
        public DateTime CreatedAt { get; set; }
    }

    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class AnalyticsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public AnalyticsController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet("recent-applications")]
        public async Task<IActionResult> GetRecentApplications()
        {
            var userRole = HttpContext.Items["UserRole"]?.ToString();
            var userClientCode = HttpContext.Items["ClientCode"]?.ToString();

            // 1. Home Loans
            var homeQuery = _context.HomeLoanApplications.AsQueryable();
            // 2. Personal Loans
            var personalQuery = _context.PersonalLoans.AsQueryable();
            // 3. Business Loans
            var businessQuery = _context.BusinessLoanApplications.AsQueryable();

            if (userRole != "SUPER_ADMIN")
            {
                if (string.IsNullOrEmpty(userClientCode)) return BadRequest(new { message = "ClientCode not found in token." });
                homeQuery = homeQuery.Where(l => l.ClientCode == userClientCode);
                personalQuery = personalQuery.Where(l => l.ClientCode == userClientCode);
                businessQuery = businessQuery.Where(l => l.ClientCode == userClientCode);
            }

            var homeLoansList = await homeQuery
                .OrderByDescending(l => l.CreatedAt)
                .Take(10)
                .ToListAsync();

            var homeLoans = homeLoansList.Select(l => new RecentApplicationDto
                {
                    Id = l.Id,
                    ApplicationNo = l.ApplicationNo,
                    ApplicantName = l.ApplicantName ?? "N/A",
                    LoanType = "Home Loan",
                    Amount = decimal.TryParse(l.LoanAmountNum, out var amt) ? amt : 0,
                    Status = l.Status == "DRAFT" ? "Draft" : l.Status,
                    CreatedAt = l.CreatedAt
                })
                .ToList();

            var personalLoansList = await personalQuery
                .OrderByDescending(l => l.CreatedAt)
                .Take(10)
                .ToListAsync();

            var personalLoans = personalLoansList.Select(l => new RecentApplicationDto
                {
                    Id = l.Id,
                    ApplicationNo = l.ApplicationNo ?? "N/A",
                    ApplicantName = l.ApplicantName ?? "N/A",
                    LoanType = "Personal Loan",
                    Amount = l.LoanAmount ?? 0,
                    Status = string.IsNullOrEmpty(l.ApplicationNo) ? "Draft" : "Submitted",
                    CreatedAt = l.CreatedAt
                })
                .ToList();

            var businessLoansList = await businessQuery
                .OrderByDescending(l => l.CreatedAt)
                .Take(10)
                .ToListAsync();

            var businessLoans = businessLoansList.Select(l => new RecentApplicationDto
                {
                    Id = l.Id,
                    ApplicationNo = l.ApplicationNo ?? "N/A",
                    ApplicantName = l.ApplicantName ?? "N/A",
                    LoanType = "Business Loan",
                    Amount = l.LoanAmount ?? 0,
                    Status = l.Status,
                    CreatedAt = l.CreatedAt
                })
                .ToList();

            var allRecent = homeLoans
                .Concat(personalLoans)
                .Concat(businessLoans)
                .OrderByDescending(l => l.CreatedAt)
                .Take(20)
                .ToList();

            return Ok(allRecent);
        }

        [HttpGet("kyc-stats")]
        public async Task<IActionResult> GetKycStats()
        {
            var userRole = HttpContext.Items["UserRole"]?.ToString();
            var userClientCode = HttpContext.Items["ClientCode"]?.ToString();

            IQueryable<VerifiedAadhar> aadharQuery = _context.VerifiedAadhars;
            IQueryable<OtpVerification> otpQuery = _context.OtpVerifications;

            if (userRole != "SUPER_ADMIN")
            {
                if (string.IsNullOrEmpty(userClientCode)) return BadRequest(new { message = "ClientCode not found in token." });
                aadharQuery = aadharQuery.Where(a => a.ClientCode == userClientCode);
                otpQuery = otpQuery.Where(o => o.ClientCode == userClientCode);
            }

            // DbContext is not thread-safe, so we must await these sequentially
            var verifiedAadharCount = await aadharQuery.CountAsync();
            var verifiedMobileCount = await otpQuery.CountAsync(o => o.IsVerified);
            
            var nowUtc = DateTime.UtcNow;
            
            var pendingMobileCount = await otpQuery.CountAsync(o => !o.IsVerified && o.ExpiresAt > nowUtc);
            var failedMobileCount = await otpQuery.CountAsync(o => !o.IsVerified && o.ExpiresAt <= nowUtc);

            var totalVerified = verifiedAadharCount + verifiedMobileCount;
            var totalPending = pendingMobileCount;
            var totalFailed = failedMobileCount;

            // Trend Data Optimization: Fetch all in 2 queries instead of 10
            var nowLocal = DateTime.Now;
            var fiveMonthsAgoLocal = new DateTime(nowLocal.Year, nowLocal.Month, 1).AddMonths(-4);
            var fiveMonthsAgoUtc = fiveMonthsAgoLocal.ToUniversalTime();

            // Fetch Aadhaar dates (minimal projection)
            var aadharDates = await aadharQuery
                .Where(a => a.VerifiedAt >= fiveMonthsAgoLocal)
                .Select(a => a.VerifiedAt)
                .ToListAsync();

            // Fetch Mobile dates
            var mobileDates = await otpQuery
                .Where(o => o.IsVerified && o.CreatedAt >= fiveMonthsAgoUtc)
                .Select(o => o.CreatedAt)
                .ToListAsync();

            var trendData = new List<object>();
            for (int i = 4; i >= 0; i--)
            {
                var monthDate = nowLocal.AddMonths(-i);
                
                var aadharInMonth = aadharDates.Count(d => d.Month == monthDate.Month && d.Year == monthDate.Year);
                
                // For mobile, we need to compare using local time parts for consistent grouping if that's what's expected
                var mobileInMonth = mobileDates.Count(d => {
                    var local = d.ToLocalTime();
                    return local.Month == monthDate.Month && local.Year == monthDate.Year;
                });

                trendData.Add(new
                {
                    name = monthDate.ToString("MMM"),
                    value = aadharInMonth + mobileInMonth
                });
            }

            return Ok(new
            {
                pieData = new[]
                {
                    new { name = "Verified", value = totalVerified, color = "#10b981" },
                    new { name = "Pending", value = totalPending, color = "#f59e0b" },
                    new { name = "Failed", value = totalFailed, color = "#ef4444" }
                },
                stats = new
                {
                    totalVerified = totalVerified,
                    averageTime = "12 mins", 
                    averageTrend = 42
                },
                trendData = trendData
            });
        }
    }
}
