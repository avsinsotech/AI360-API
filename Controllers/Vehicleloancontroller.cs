// using Microsoft.AspNetCore.Authorization;
// using Microsoft.AspNetCore.Mvc;
// using Microsoft.EntityFrameworkCore;
// using System.Text.Json;
// using TushGptBackend.Data;
// using TushGptBackend.Dtos.VehicleLoan;
// using TushGptBackend.Models;
// using TushGptBackend.Services;

// namespace TushGptBackend.Controllers
// {
//     [ApiController]
//     [Route("api/vehicle-loan")]
//     [Authorize]
//     public class VehicleLoanController : ControllerBase
//     {
//         private readonly AppDbContext _db;
       
//         public VehicleLoanController(AppDbContext db, AuditService audit)
//         {
//             _db = db;
          
//         }

//         // ── Helper: get ClientCode from JWT ────────────────────────────────
//         private string GetClientCode() =>
//             HttpContext.Items["ClientCode"]?.ToString() ?? "";

//         // ══════════════════════════════════════════════════════════════════
//         // POST /api/vehicle-loan/draft
//         // Save a draft (auto-save from frontend)
//         // ══════════════════════════════════════════════════════════════════
//         [HttpPost("draft")]
//         public async Task<IActionResult> SaveDraft([FromBody] VehicleLoanDraftDto dto)
//         {
//             var clientCode = GetClientCode();
//             var app = BuildApplication(dto, clientCode, "DRAFT");
//             _db.VehicleLoanApplications.Add(app);
//             await _db.SaveChangesAsync();
          
//             return Ok(new { success = true, id = app.Id, message = "Draft saved successfully." });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // PUT /api/vehicle-loan/draft/{id}
//         // Update existing draft
//         // ══════════════════════════════════════════════════════════════════
//         [HttpPut("draft/{id}")]
//         public async Task<IActionResult> UpdateDraft(int id, [FromBody] VehicleLoanDraftDto dto)
//         {
//             var clientCode = GetClientCode();
//             var existing = await _db.VehicleLoanApplications
//                 .Include(a => a.Borrower)
//                 .Include(a => a.Guarantor1)
//                 .Include(a => a.Guarantor2)
//                 .Include(a => a.ExtraGuarantors)
//                 .Include(a => a.NewVehicle)
//                 .Include(a => a.OldVehicle)
//                 .Include(a => a.Insurance)
//                 .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

//             if (existing == null)
//                 return NotFound(new { success = false, message = "Draft not found." });

//             if (existing.Status != "DRAFT")
//                 return BadRequest(new { success = false, message = "Only DRAFT applications can be updated." });

//             // Remove old child records and replace
//             RemoveChildRecords(existing);
//             await _db.SaveChangesAsync();

//             // Update fields
//             MapBasicFields(existing, dto);
//             existing.UpdatedAt = DateTime.UtcNow;
//             AddChildRecords(existing, dto);

//             await _db.SaveChangesAsync();
//             return Ok(new { success = true, id = existing.Id, message = "Draft updated." });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // POST /api/vehicle-loan/submit
//         // Final submit of the form
//         // ══════════════════════════════════════════════════════════════════
//         [HttpPost("submit")]
//         public async Task<IActionResult> Submit([FromBody] VehicleLoanSubmitDto dto)
//         {
//             var clientCode = GetClientCode();
//             var app = BuildApplication(dto, clientCode, "SUBMITTED");
//             _db.VehicleLoanApplications.Add(app);
//             await _db.SaveChangesAsync();
//               return Ok(new { success = true, id = app.Id, message = "Application submitted successfully." });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // POST /api/vehicle-loan/submit/{draftId}
//         // Convert existing draft to submitted
//         // ══════════════════════════════════════════════════════════════════
//         [HttpPost("submit/{draftId}")]
//         public async Task<IActionResult> SubmitDraft(int draftId, [FromBody] VehicleLoanSubmitDto dto)
//         {
//             var clientCode = GetClientCode();
//             var existing = await _db.VehicleLoanApplications
//                 .Include(a => a.Borrower)
//                 .Include(a => a.Guarantor1)
//                 .Include(a => a.Guarantor2)
//                 .Include(a => a.ExtraGuarantors)
//                 .Include(a => a.NewVehicle)
//                 .Include(a => a.OldVehicle)
//                 .Include(a => a.Insurance)
//                 .FirstOrDefaultAsync(a => a.Id == draftId && a.ClientCode == clientCode);

//             if (existing == null)
//                 return NotFound(new { success = false, message = "Draft not found." });

//             RemoveChildRecords(existing);
//             await _db.SaveChangesAsync();

//             MapBasicFields(existing, dto);
//             existing.Status = "SUBMITTED";
//             existing.UpdatedAt = DateTime.UtcNow;
//             AddChildRecords(existing, dto);

//             await _db.SaveChangesAsync();
           
//             return Ok(new { success = true, id = existing.Id, message = "Application submitted successfully." });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // GET /api/vehicle-loan
//         // List all applications for this client
//         // ══════════════════════════════════════════════════════════════════
//         [HttpGet]
//         public async Task<IActionResult> GetAll(
//             [FromQuery] string? status,
//             [FromQuery] string? search,
//             [FromQuery] int page = 1,
//             [FromQuery] int pageSize = 20)
//         {
//             var clientCode = GetClientCode();
//             var query = _db.VehicleLoanApplications
//                 .Include(a => a.Borrower)
//                 .Where(a => a.ClientCode == clientCode)
//                 .AsQueryable();

//             if (!string.IsNullOrEmpty(status))
//                 query = query.Where(a => a.Status == status.ToUpper());

//             if (!string.IsNullOrEmpty(search))
//                 query = query.Where(a =>
//                     (a.ArjdarNaav != null && a.ArjdarNaav.Contains(search)) ||
//                     (a.KarjKhate != null && a.KarjKhate.Contains(search)) ||
//                     (a.SaCra != null && a.SaCra.Contains(search)));

//             var total = await query.CountAsync();
//             var items = await query
//                 .OrderByDescending(a => a.CreatedAt)
//                 .Skip((page - 1) * pageSize)
//                 .Take(pageSize)
//                 .Select(a => new VehicleLoanListItemDto
//                 {
//                     Id = a.Id,
//                     ClientCode = a.ClientCode,
//                     ArjdarNaav = a.ArjdarNaav,
//                     KarjRakkam = a.KarjRakkam,
//                     Shakha = a.Shakha,
//                     Status = a.Status,
//                     Dinank = a.Dinank,
//                     CreatedAt = a.CreatedAt,
//                     UpdatedAt = a.UpdatedAt,
//                     BorrowerMobile = a.Borrower != null ? a.Borrower.Mobile : null
//                 })
//                 .ToListAsync();

//             return Ok(new
//             {
//                 success = true,
//                 total,
//                 page,
//                 pageSize,
//                 totalPages = (int)Math.Ceiling(total / (double)pageSize),
//                 data = items
//             });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // GET /api/vehicle-loan/{id}
//         // Get full detail of one application
//         // ══════════════════════════════════════════════════════════════════
//         [HttpGet("{id}")]
//         public async Task<IActionResult> GetById(int id)
//         {
//             var clientCode = GetClientCode();
//             var app = await _db.VehicleLoanApplications
//                 .Include(a => a.Borrower)
//                 .Include(a => a.Guarantor1)
//                 .Include(a => a.Guarantor2)
//                 .Include(a => a.ExtraGuarantors)
//                 .Include(a => a.NewVehicle)
//                 .Include(a => a.OldVehicle)
//                 .Include(a => a.Insurance)
//                 .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

//             if (app == null)
//                 return NotFound(new { success = false, message = "Application not found." });

//             return Ok(new { success = true, data = MapToDetailDto(app) });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // PATCH /api/vehicle-loan/{id}/status
//         // Update status: APPROVED / REJECTED / UNDER_REVIEW
//         // ══════════════════════════════════════════════════════════════════
//         [HttpPatch("{id}/status")]
//         public async Task<IActionResult> UpdateStatus(int id, [FromBody] VehicleLoanStatusDto dto)
//         {
//             var clientCode = GetClientCode();
//             var app = await _db.VehicleLoanApplications
//                 .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

//             if (app == null)
//                 return NotFound(new { success = false, message = "Application not found." });

//             var allowed = new[] { "SUBMITTED", "UNDER_REVIEW", "APPROVED", "REJECTED", "DISBURSED" };
//             if (!allowed.Contains(dto.Status.ToUpper()))
//                 return BadRequest(new { success = false, message = $"Invalid status. Allowed: {string.Join(", ", allowed)}" });

//             app.Status = dto.Status.ToUpper();
//             app.UpdatedAt = DateTime.UtcNow;
//             await _db.SaveChangesAsync();
         
//             return Ok(new { success = true, message = $"Status updated to {dto.Status}." });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // DELETE /api/vehicle-loan/{id}
//         // Delete draft only
//         // ══════════════════════════════════════════════════════════════════
//         [HttpDelete("{id}")]
//         public async Task<IActionResult> Delete(int id)
//         {
//             var clientCode = GetClientCode();
//             var app = await _db.VehicleLoanApplications
//                 .Include(a => a.Borrower)
//                 .Include(a => a.Guarantor1)
//                 .Include(a => a.Guarantor2)
//                 .Include(a => a.ExtraGuarantors)
//                 .Include(a => a.NewVehicle)
//                 .Include(a => a.OldVehicle)
//                 .Include(a => a.Insurance)
//                 .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

//             if (app == null)
//                 return NotFound(new { success = false, message = "Application not found." });

//             if (app.Status != "DRAFT")
//                 return BadRequest(new { success = false, message = "Only DRAFT applications can be deleted." });

//             _db.VehicleLoanApplications.Remove(app);
//             await _db.SaveChangesAsync();
//                 return Ok(new { success = true, message = "Draft deleted." });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // GET /api/vehicle-loan/stats
//         // Count by status for dashboard
//         // ══════════════════════════════════════════════════════════════════
//         [HttpGet("stats")]
//         public async Task<IActionResult> GetStats()
//         {
//             var clientCode = GetClientCode();
//             var stats = await _db.VehicleLoanApplications
//                 .Where(a => a.ClientCode == clientCode)
//                 .GroupBy(a => a.Status)
//                 .Select(g => new { Status = g.Key, Count = g.Count() })
//                 .ToListAsync();

//             var total = await _db.VehicleLoanApplications.CountAsync(a => a.ClientCode == clientCode);
//             return Ok(new { success = true, total, stats });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // GET /api/vehicle-loan/{id}/raw-json
//         // Get the raw JSON snapshot for print preview re-generation
//         // ══════════════════════════════════════════════════════════════════
//         [HttpGet("{id}/raw-json")]
//         public async Task<IActionResult> GetRawJson(int id)
//         {
//             var clientCode = GetClientCode();
//             var app = await _db.VehicleLoanApplications
//                 .Where(a => a.Id == id && a.ClientCode == clientCode)
//                 .Select(a => new { a.Id, a.RawJson, a.Status })
//                 .FirstOrDefaultAsync();

//             if (app == null)
//                 return NotFound(new { success = false, message = "Application not found." });

//             return Ok(new { success = true, id = app.Id, status = app.Status, rawJson = app.RawJson });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // GET /api/vehicle-loan/search
//         // Full-text search across applicant name, mobile, vehicle number
//         // ══════════════════════════════════════════════════════════════════
//         [HttpGet("search")]
//         public async Task<IActionResult> Search([FromQuery] string q, [FromQuery] int limit = 10)
//         {
//             if (string.IsNullOrWhiteSpace(q))
//                 return BadRequest(new { success = false, message = "Query is required." });

//             var clientCode = GetClientCode();
//             var results = await _db.VehicleLoanApplications
//                 .Include(a => a.Borrower)
//                 .Include(a => a.OldVehicle)
//                 .Where(a => a.ClientCode == clientCode && (
//                     (a.ArjdarNaav != null && a.ArjdarNaav.Contains(q)) ||
//                     (a.KarjKhate != null && a.KarjKhate.Contains(q)) ||
//                     (a.SaCra != null && a.SaCra.Contains(q)) ||
//                     (a.Borrower != null && a.Borrower.Mobile != null && a.Borrower.Mobile.Contains(q)) ||
//                     (a.OldVehicle != null && a.OldVehicle.VehicleNo != null && a.OldVehicle.VehicleNo.Contains(q))
//                 ))
//                 .OrderByDescending(a => a.CreatedAt)
//                 .Take(limit)
//                 .Select(a => new VehicleLoanListItemDto
//                 {
//                     Id = a.Id,
//                     ClientCode = a.ClientCode,
//                     ArjdarNaav = a.ArjdarNaav,
//                     KarjRakkam = a.KarjRakkam,
//                     Shakha = a.Shakha,
//                     Status = a.Status,
//                     Dinank = a.Dinank,
//                     CreatedAt = a.CreatedAt,
//                     UpdatedAt = a.UpdatedAt,
//                     BorrowerMobile = a.Borrower != null ? a.Borrower.Mobile : null
//                 })
//                 .ToListAsync();

//             return Ok(new { success = true, count = results.Count, data = results });
//         }

//         // ══════════════════════════════════════════════════════════════════
//         // PRIVATE: Build Application from DTO
//         // ══════════════════════════════════════════════════════════════════
//         private VehicleLoanApplication BuildApplication(VehicleLoanSubmitDto dto, string clientCode, string status)
//         {
//             var app = new VehicleLoanApplication { ClientCode = clientCode, Status = status };
//             MapBasicFields(app, dto);
//             AddChildRecords(app, dto);
//             return app;
//         }

//         private void MapBasicFields(VehicleLoanApplication app, VehicleLoanSubmitDto dto)
//         {
//             app.Dinank = dto.Dinank;
//             app.SaCra = dto.SaCra;
//             app.KarjKhate = dto.KarjKhate;
//             app.Shakha = dto.Shakha;
//             app.ArjdarNaav = dto.ArjdarNaav;
//             app.ArjdarVay = dto.ArjdarVay;
//             app.KarjRakkam = dto.KarjRakkam;
//             app.Akshari = dto.Akshari;
//             app.ParatfedKalavadhi = dto.ParatfedKalavadhi;
//             app.PahilaHapta = dto.PahilaHapta;
//             app.Tarikh = dto.Tarikh;
//             app.Karan = dto.Karan;
//             app.Vaivahik = dto.Vaivahik;
//             app.Avalambun = dto.Avalambun;
//             app.Jameen1Naav = dto.Jameen1Naav;
//             app.Jameen1Vay = dto.Jameen1Vay;
//             app.Jameen2Naav = dto.Jameen2Naav;
//             app.Jameen2Vay = dto.Jameen2Vay;
//             app.Jameen3Naav = dto.Jameen3Naav;
//             app.Jameen3Vay = dto.Jameen3Vay;
//             app.RawJson = dto.RawJson;
//         }

//         private void AddChildRecords(VehicleLoanApplication app, VehicleLoanSubmitDto dto)
//         {
//             // Borrower
//             if (dto.Borrower != null)
//                 app.Borrower = MapPerson<VehicleLoanBorrower>(dto.Borrower);

//             // Guarantor 1
//             if (dto.Guarantor1 != null)
//             {
//                 app.Guarantor1 = MapPerson<VehicleLoanGuarantor>(dto.Guarantor1);
//                 app.Guarantor1.GuarantorNumber = 1;
//             }

//             // Guarantor 2
//             if (dto.Guarantor2 != null)
//             {
//                 app.Guarantor2 = MapPerson<VehicleLoanGuarantor>(dto.Guarantor2);
//                 app.Guarantor2.GuarantorNumber = 2;
//             }

//             // Extra Guarantors
//             if (dto.ExtraGuarantors != null)
//             {
//                 int gNum = 3;
//                 foreach (var eg in dto.ExtraGuarantors)
//                 {
//                     var extra = MapPerson<VehicleLoanExtraGuarantor>(eg);
//                     extra.FrontendId = eg.FrontendId;
//                     extra.GuarantorNumber = eg.GuarantorNumber > 0 ? eg.GuarantorNumber : gNum;
//                     app.ExtraGuarantors.Add(extra);
//                     gNum++;
//                 }
//             }

//             // New Vehicle
//             if (dto.NewVehicle != null)
//             {
//                 app.NewVehicle = new VehicleLoanNewVehicle
//                 {
//                     VahanaVapar = dto.NewVehicle.VahanaVapar,
//                     CompanyNaav = dto.NewVehicle.CompanyNaav,
//                     VahanaPrakar = dto.NewVehicle.VahanaPrakar,
//                     NirmitVarsh = dto.NewVehicle.NirmitVarsh,
//                     Model = dto.NewVehicle.Model,
//                     FuelType = dto.NewVehicle.FuelType,
//                     DealerNaav = dto.NewVehicle.DealerNaav,
//                     DealerPatta = dto.NewVehicle.DealerPatta,
//                     DealerMobile = dto.NewVehicle.DealerMobile,
//                     DealerTel = dto.NewVehicle.DealerTel,
//                     DealerEmail = dto.NewVehicle.DealerEmail,
//                     Kimat = dto.NewVehicle.Kimat,
//                     Booking = dto.NewVehicle.Booking,
//                     Shillak = dto.NewVehicle.Shillak,
//                     DepositYes = dto.NewVehicle.DepositYes,
//                     DepositAmt = dto.NewVehicle.DepositAmt,
//                     ParkingThikan = dto.NewVehicle.ParkingThikan,
//                     PermitNo = dto.NewVehicle.PermitNo,
//                     PermitRenew = dto.NewVehicle.PermitRenew,
//                     OtherVehicleYes = dto.NewVehicle.OtherVehicleYes,
//                     OtherVehicleNo = dto.NewVehicle.OtherVehicleNo,
//                     OtherVehicleType = dto.NewVehicle.OtherVehicleType,
//                     OtherVehicleModel = dto.NewVehicle.OtherVehicleModel,
//                     OtherVehicleYear = dto.NewVehicle.OtherVehicleYear
//                 };
//             }

//             // Old Vehicle
//             if (dto.OldVehicle != null)
//             {
//                 app.OldVehicle = new VehicleLoanOldVehicle
//                 {
//                     VahanaVapar = dto.OldVehicle.VahanaVapar,
//                     DealerNaav = dto.OldVehicle.DealerNaav,
//                     DealerPatta = dto.OldVehicle.DealerPatta,
//                     DealerMobile = dto.OldVehicle.DealerMobile,
//                     DealerTel = dto.OldVehicle.DealerTel,
//                     DealerEmail = dto.OldVehicle.DealerEmail,
//                     CompanyNaav = dto.OldVehicle.CompanyNaav,
//                     VehicleNo = dto.OldVehicle.VehicleNo,
//                     RTO = dto.OldVehicle.RTO,
//                     VahanaPrakar = dto.OldVehicle.VahanaPrakar,
//                     NirmitVarsh = dto.OldVehicle.NirmitVarsh,
//                     EngineNo = dto.OldVehicle.EngineNo,
//                     ChassisNo = dto.OldVehicle.ChassisNo,
//                     Model = dto.OldVehicle.Model,
//                     FuelType = dto.OldVehicle.FuelType,
//                     FitnessNo = dto.OldVehicle.FitnessNo,
//                     FitnessRenew = dto.OldVehicle.FitnessRenew,
//                     ParkingThikan = dto.OldVehicle.ParkingThikan,
//                     PermitNo = dto.OldVehicle.PermitNo,
//                     PermitArea = dto.OldVehicle.PermitArea,
//                     PermitRenewDate = dto.OldVehicle.PermitRenewDate,
//                     PermitFrom = dto.OldVehicle.PermitFrom,
//                     PermitTo = dto.OldVehicle.PermitTo,
//                     RoadTax = dto.OldVehicle.RoadTax,
//                     RoadTaxPeriod = dto.OldVehicle.RoadTaxPeriod,
//                     OtherVehicleYes = dto.OldVehicle.OtherVehicleYes,
//                     OtherVehicleNo = dto.OldVehicle.OtherVehicleNo,
//                     OtherVehicleType = dto.OldVehicle.OtherVehicleType,
//                     OtherVehicleModel = dto.OldVehicle.OtherVehicleModel,
//                     OtherVehicleYear = dto.OldVehicle.OtherVehicleYear
//                 };
//             }

//             // Insurance
//             if (dto.Insurance != null)
//             {
//                 app.Insurance = new VehicleLoanInsurance
//                 {
//                     InsCompanyNaav = dto.Insurance.InsCompanyNaav,
//                     InsAddress = dto.Insurance.InsAddress,
//                     InsPolicy = dto.Insurance.InsPolicy,
//                     InsDurFrom = dto.Insurance.InsDurFrom,
//                     InsDurTo = dto.Insurance.InsDurTo,
//                     InsAmount = dto.Insurance.InsAmount,
//                     InsPremium = dto.Insurance.InsPremium,
//                     OldKimat = dto.Insurance.OldKimat,
//                     OldAdvance = dto.Insurance.OldAdvance,
//                     OldShillak = dto.Insurance.OldShillak,
//                     OldValuationPrice = dto.Insurance.OldValuationPrice,
//                     OldDepositYes = dto.Insurance.OldDepositYes,
//                     OldDepositAmt = dto.Insurance.OldDepositAmt,
//                     LifeInsCompany = dto.Insurance.LifeInsCompany,
//                     LifeInsAddress = dto.Insurance.LifeInsAddress,
//                     LifeInsPolicy = dto.Insurance.LifeInsPolicy,
//                     LifeInsDurFrom = dto.Insurance.LifeInsDurFrom,
//                     LifeInsDurTo = dto.Insurance.LifeInsDurTo,
//                     LifeInsAmount = dto.Insurance.LifeInsAmount,
//                     LifeInsPremium = dto.Insurance.LifeInsPremium,
//                     LifeInsPremiumType = dto.Insurance.LifeInsPremiumType,
//                     LifeInsLoanYes = dto.Insurance.LifeInsLoanYes,
//                     LifeInsLoanBank = dto.Insurance.LifeInsLoanBank,
//                     LifeInsLoanAmount = dto.Insurance.LifeInsLoanAmount,
//                     LifeInsLoanDate = dto.Insurance.LifeInsLoanDate,
//                     LifeInsLoanBalance = dto.Insurance.LifeInsLoanBalance
//                 };
//             }
//         }

//         private void RemoveChildRecords(VehicleLoanApplication app)
//         {
//             if (app.Borrower != null) _db.VehicleLoanBorrowers.Remove(app.Borrower);
//             if (app.Guarantor1 != null) _db.VehicleLoanGuarantors.Remove(app.Guarantor1);
//             if (app.Guarantor2 != null) _db.VehicleLoanGuarantors.Remove(app.Guarantor2);
//             if (app.ExtraGuarantors?.Any() == true) _db.VehicleLoanExtraGuarantors.RemoveRange(app.ExtraGuarantors);
//             if (app.NewVehicle != null) _db.VehicleLoanNewVehicles.Remove(app.NewVehicle);
//             if (app.OldVehicle != null) _db.VehicleLoanOldVehicles.Remove(app.OldVehicle);
//             if (app.Insurance != null) _db.VehicleLoanInsurances.Remove(app.Insurance);
//         }

//         private T MapPerson<T>(VehicleLoanPersonDto dto) where T : VehicleLoanPersonBase, new()
//         {
//             return new T
//             {
//                 Photo = dto.Photo,
//                 Naav = dto.Naav,
//                 Vay = dto.Vay,
//                 SabasadNo = dto.SabasadNo,
//                 Shares = dto.Shares,
//                 SharesRakkam = dto.SharesRakkam,
//                 VadilNaav = dto.VadilNaav,
//                 VadilVay = dto.VadilVay,
//                 AaiNaav = dto.AaiNaav,
//                 AaiVay = dto.AaiVay,
//                 Patta = dto.Patta,
//                 PinKod = dto.PinKod,
//                 Durdhvani = dto.Durdhvani,
//                 Mobile = dto.Mobile,
//                 Email = dto.Email,
//                 JageSwaarupJson = dto.JageSwaarup != null
//                     ? JsonSerializer.Serialize(dto.JageSwaarup)
//                     : null,
//                 Kalavadhi_m = dto.Kalavadhi_m,
//                 Kalavadhi_v = dto.Kalavadhi_v,
//                 Vaivahik = dto.Vaivahik,
//                 Avalambun = dto.Avalambun,
//                 Company = dto.Company,
//                 CompanyPatta = dto.CompanyPatta,
//                 CompanyPin = dto.CompanyPin,
//                 CompanyTel = dto.CompanyTel,
//                 CompanyMobile = dto.CompanyMobile,
//                 CompanyEmail = dto.CompanyEmail,
//                 Vibhag = dto.Vibhag,
//                 Hudda = dto.Hudda,
//                 EmpCode = dto.EmpCode,
//                 Karj_m = dto.Karj_m,
//                 Karj_v = dto.Karj_v,
//                 Seva = dto.Seva,
//                 MonthlyVetan = dto.MonthlyVetan,
//                 Kapat = dto.Kapat,
//                 Niwal = dto.Niwal,
//                 Vaarshik = dto.Vaarshik,
//                 Kharcha = dto.Kharcha,
//                 NiwalVaarshik = dto.NiwalVaarshik,
//                 Kutumb = dto.Kutumb,
//                 KutumbType = dto.KutumbType,
//                 ShetiNaav = dto.ShetiNaav,
//                 ShetiNaate = dto.ShetiNaate,
//                 GaavMukkam = dto.GaavMukkam,
//                 GaavPost = dto.GaavPost,
//                 GaavTaluka = dto.GaavTaluka,
//                 GaavJilha = dto.GaavJilha,
//                 GaavRajya = dto.GaavRajya,
//                 GaavPin = dto.GaavPin,
//                 GaavDurdhvani = dto.GaavDurdhvani,
//                 GaavMobile = dto.GaavMobile,
//                 PurvKarjPrakar = dto.PurvKarjPrakar,
//                 PurvKhate = dto.PurvKhate,
//                 PurvRakkam = dto.PurvRakkam,
//                 PurvDin1 = dto.PurvDin1,
//                 PurvDin2 = dto.PurvDin2,
//                 Jam94aKarjdarNaav = dto.Jam94aKarjdarNaav,
//                 Jam94aPrakar = dto.Jam94aPrakar,
//                 Jam94aKhate = dto.Jam94aKhate,
//                 Jam94aRakkam = dto.Jam94aRakkam,
//                 Jam94aDin1 = dto.Jam94aDin1,
//                 Jam94aDin2 = dto.Jam94aDin2,
//                 Jam94bKarjdarNaav = dto.Jam94bKarjdarNaav,
//                 Jam94bPrakar = dto.Jam94bPrakar,
//                 Jam94bKhate = dto.Jam94bKhate,
//                 Jam94bRakkam = dto.Jam94bRakkam,
//                 Jam94bDin1 = dto.Jam94bDin1,
//                 Jam94bDin2 = dto.Jam94bDin2,
//                 Kutumb95Naav = dto.Kutumb95Naav,
//                 Kutumb95Prakar = dto.Kutumb95Prakar,
//                 Kutumb95Khate = dto.Kutumb95Khate,
//                 Kutumb95Rakkam = dto.Kutumb95Rakkam,
//                 Kutumb95Din1 = dto.Kutumb95Din1,
//                 Kutumb95Din2 = dto.Kutumb95Din2,
//                 Bank96Naav = dto.Bank96Naav,
//                 Bank96Shakha = dto.Bank96Shakha,
//                 Bank96Prakar = dto.Bank96Prakar,
//                 Bank96Khate = dto.Bank96Khate,
//                 Bank96Rakkam = dto.Bank96Rakkam,
//                 Bank96Din1 = dto.Bank96Din1,
//                 Bank96Din2 = dto.Bank96Din2,
//                 Dinank = dto.Dinank,
//                 Thikan = dto.Thikan
//             };
//         }

//         private VehicleLoanPersonDto MapPersonToDto(VehicleLoanPersonBase? p)
//         {
//             if (p == null) return new VehicleLoanPersonDto();
//             return new VehicleLoanPersonDto
//             {
//                 Photo = p.Photo,
//                 Naav = p.Naav,
//                 Vay = p.Vay,
//                 SabasadNo = p.SabasadNo,
//                 Shares = p.Shares,
//                 SharesRakkam = p.SharesRakkam,
//                 VadilNaav = p.VadilNaav,
//                 VadilVay = p.VadilVay,
//                 AaiNaav = p.AaiNaav,
//                 AaiVay = p.AaiVay,
//                 Patta = p.Patta,
//                 PinKod = p.PinKod,
//                 Durdhvani = p.Durdhvani,
//                 Mobile = p.Mobile,
//                 Email = p.Email,
//                 JageSwaarup = p.JageSwaarupJson != null
//                     ? JsonSerializer.Deserialize<List<string>>(p.JageSwaarupJson)
//                     : null,
//                 Kalavadhi_m = p.Kalavadhi_m,
//                 Kalavadhi_v = p.Kalavadhi_v,
//                 Vaivahik = p.Vaivahik,
//                 Avalambun = p.Avalambun,
//                 Company = p.Company,
//                 CompanyPatta = p.CompanyPatta,
//                 CompanyPin = p.CompanyPin,
//                 CompanyTel = p.CompanyTel,
//                 CompanyMobile = p.CompanyMobile,
//                 CompanyEmail = p.CompanyEmail,
//                 Vibhag = p.Vibhag,
//                 Hudda = p.Hudda,
//                 EmpCode = p.EmpCode,
//                 Karj_m = p.Karj_m,
//                 Karj_v = p.Karj_v,
//                 Seva = p.Seva,
//                 MonthlyVetan = p.MonthlyVetan,
//                 Kapat = p.Kapat,
//                 Niwal = p.Niwal,
//                 Vaarshik = p.Vaarshik,
//                 Kharcha = p.Kharcha,
//                 NiwalVaarshik = p.NiwalVaarshik,
//                 Kutumb = p.Kutumb,
//                 KutumbType = p.KutumbType,
//                 ShetiNaav = p.ShetiNaav,
//                 ShetiNaate = p.ShetiNaate,
//                 GaavMukkam = p.GaavMukkam,
//                 GaavPost = p.GaavPost,
//                 GaavTaluka = p.GaavTaluka,
//                 GaavJilha = p.GaavJilha,
//                 GaavRajya = p.GaavRajya,
//                 GaavPin = p.GaavPin,
//                 GaavDurdhvani = p.GaavDurdhvani,
//                 GaavMobile = p.GaavMobile,
//                 PurvKarjPrakar = p.PurvKarjPrakar,
//                 PurvKhate = p.PurvKhate,
//                 PurvRakkam = p.PurvRakkam,
//                 PurvDin1 = p.PurvDin1,
//                 PurvDin2 = p.PurvDin2,
//                 Jam94aKarjdarNaav = p.Jam94aKarjdarNaav,
//                 Jam94aPrakar = p.Jam94aPrakar,
//                 Jam94aKhate = p.Jam94aKhate,
//                 Jam94aRakkam = p.Jam94aRakkam,
//                 Jam94aDin1 = p.Jam94aDin1,
//                 Jam94aDin2 = p.Jam94aDin2,
//                 Jam94bKarjdarNaav = p.Jam94bKarjdarNaav,
//                 Jam94bPrakar = p.Jam94bPrakar,
//                 Jam94bKhate = p.Jam94bKhate,
//                 Jam94bRakkam = p.Jam94bRakkam,
//                 Jam94bDin1 = p.Jam94bDin1,
//                 Jam94bDin2 = p.Jam94bDin2,
//                 Kutumb95Naav = p.Kutumb95Naav,
//                 Kutumb95Prakar = p.Kutumb95Prakar,
//                 Kutumb95Khate = p.Kutumb95Khate,
//                 Kutumb95Rakkam = p.Kutumb95Rakkam,
//                 Kutumb95Din1 = p.Kutumb95Din1,
//                 Kutumb95Din2 = p.Kutumb95Din2,
//                 Bank96Naav = p.Bank96Naav,
//                 Bank96Shakha = p.Bank96Shakha,
//                 Bank96Prakar = p.Bank96Prakar,
//                 Bank96Khate = p.Bank96Khate,
//                 Bank96Rakkam = p.Bank96Rakkam,
//                 Bank96Din1 = p.Bank96Din1,
//                 Bank96Din2 = p.Bank96Din2,
//                 Dinank = p.Dinank,
//                 Thikan = p.Thikan
//             };
//         }

//         private VehicleLoanDetailDto MapToDetailDto(VehicleLoanApplication app)
//         {
//             var dto = new VehicleLoanDetailDto
//             {
//                 Id = app.Id,
//                 ClientCode = app.ClientCode,
//                 Status = app.Status,
//                 Dinank = app.Dinank,
//                 SaCra = app.SaCra,
//                 KarjKhate = app.KarjKhate,
//                 Shakha = app.Shakha,
//                 ArjdarNaav = app.ArjdarNaav,
//                 ArjdarVay = app.ArjdarVay,
//                 KarjRakkam = app.KarjRakkam,
//                 Akshari = app.Akshari,
//                 ParatfedKalavadhi = app.ParatfedKalavadhi,
//                 PahilaHapta = app.PahilaHapta,
//                 Tarikh = app.Tarikh,
//                 Karan = app.Karan,
//                 Vaivahik = app.Vaivahik,
//                 Avalambun = app.Avalambun,
//                 Jameen1Naav = app.Jameen1Naav,
//                 Jameen1Vay = app.Jameen1Vay,
//                 Jameen2Naav = app.Jameen2Naav,
//                 Jameen2Vay = app.Jameen2Vay,
//                 Jameen3Naav = app.Jameen3Naav,
//                 Jameen3Vay = app.Jameen3Vay,
//                 Borrower = MapPersonToDto(app.Borrower),
//                 Guarantor1 = MapPersonToDto(app.Guarantor1),
//                 Guarantor2 = MapPersonToDto(app.Guarantor2),
//                 ExtraGuarantors = app.ExtraGuarantors?.Select(eg =>
//                 {
//                     var d = MapPersonToDto(eg);
//                     return new VehicleLoanExtraGuarantorDto
//                     {
//                         FrontendId = eg.FrontendId,
//                         GuarantorNumber = eg.GuarantorNumber,
//                         Photo = d.Photo, Naav = d.Naav, Vay = d.Vay,
//                         SabasadNo = d.SabasadNo, Shares = d.Shares, SharesRakkam = d.SharesRakkam,
//                         VadilNaav = d.VadilNaav, VadilVay = d.VadilVay,
//                         AaiNaav = d.AaiNaav, AaiVay = d.AaiVay,
//                         Patta = d.Patta, PinKod = d.PinKod, Durdhvani = d.Durdhvani,
//                         Mobile = d.Mobile, Email = d.Email, JageSwaarup = d.JageSwaarup,
//                         Kalavadhi_m = d.Kalavadhi_m, Kalavadhi_v = d.Kalavadhi_v,
//                         Vaivahik = d.Vaivahik, Avalambun = d.Avalambun,
//                         Company = d.Company, CompanyPatta = d.CompanyPatta,
//                         MonthlyVetan = d.MonthlyVetan, Niwal = d.Niwal,
//                         Bank96Naav = d.Bank96Naav, Bank96Rakkam = d.Bank96Rakkam
//                     };
//                 }).ToList(),
//                 NewVehicle = app.NewVehicle != null ? new VehicleLoanNewVehicleDto
//                 {
//                     VahanaVapar = app.NewVehicle.VahanaVapar,
//                     CompanyNaav = app.NewVehicle.CompanyNaav,
//                     VahanaPrakar = app.NewVehicle.VahanaPrakar,
//                     NirmitVarsh = app.NewVehicle.NirmitVarsh,
//                     Model = app.NewVehicle.Model,
//                     FuelType = app.NewVehicle.FuelType,
//                     DealerNaav = app.NewVehicle.DealerNaav,
//                     DealerPatta = app.NewVehicle.DealerPatta,
//                     DealerMobile = app.NewVehicle.DealerMobile,
//                     DealerTel = app.NewVehicle.DealerTel,
//                     DealerEmail = app.NewVehicle.DealerEmail,
//                     Kimat = app.NewVehicle.Kimat,
//                     Booking = app.NewVehicle.Booking,
//                     Shillak = app.NewVehicle.Shillak,
//                     DepositYes = app.NewVehicle.DepositYes,
//                     DepositAmt = app.NewVehicle.DepositAmt,
//                     ParkingThikan = app.NewVehicle.ParkingThikan,
//                     PermitNo = app.NewVehicle.PermitNo,
//                     PermitRenew = app.NewVehicle.PermitRenew,
//                     OtherVehicleYes = app.NewVehicle.OtherVehicleYes,
//                     OtherVehicleNo = app.NewVehicle.OtherVehicleNo,
//                     OtherVehicleType = app.NewVehicle.OtherVehicleType,
//                     OtherVehicleModel = app.NewVehicle.OtherVehicleModel,
//                     OtherVehicleYear = app.NewVehicle.OtherVehicleYear
//                 } : null,
//                 OldVehicle = app.OldVehicle != null ? new VehicleLoanOldVehicleDto
//                 {
//                     VahanaVapar = app.OldVehicle.VahanaVapar,
//                     DealerNaav = app.OldVehicle.DealerNaav,
//                     DealerPatta = app.OldVehicle.DealerPatta,
//                     DealerMobile = app.OldVehicle.DealerMobile,
//                     DealerTel = app.OldVehicle.DealerTel,
//                     DealerEmail = app.OldVehicle.DealerEmail,
//                     CompanyNaav = app.OldVehicle.CompanyNaav,
//                     VehicleNo = app.OldVehicle.VehicleNo,
//                     RTO = app.OldVehicle.RTO,
//                     VahanaPrakar = app.OldVehicle.VahanaPrakar,
//                     NirmitVarsh = app.OldVehicle.NirmitVarsh,
//                     EngineNo = app.OldVehicle.EngineNo,
//                     ChassisNo = app.OldVehicle.ChassisNo,
//                     Model = app.OldVehicle.Model,
//                     FuelType = app.OldVehicle.FuelType,
//                     FitnessNo = app.OldVehicle.FitnessNo,
//                     FitnessRenew = app.OldVehicle.FitnessRenew,
//                     ParkingThikan = app.OldVehicle.ParkingThikan,
//                     PermitNo = app.OldVehicle.PermitNo,
//                     PermitArea = app.OldVehicle.PermitArea,
//                     PermitRenewDate = app.OldVehicle.PermitRenewDate,
//                     PermitFrom = app.OldVehicle.PermitFrom,
//                     PermitTo = app.OldVehicle.PermitTo,
//                     RoadTax = app.OldVehicle.RoadTax,
//                     RoadTaxPeriod = app.OldVehicle.RoadTaxPeriod,
//                     OtherVehicleYes = app.OldVehicle.OtherVehicleYes,
//                     OtherVehicleNo = app.OldVehicle.OtherVehicleNo,
//                     OtherVehicleType = app.OldVehicle.OtherVehicleType,
//                     OtherVehicleModel = app.OldVehicle.OtherVehicleModel,
//                     OtherVehicleYear = app.OldVehicle.OtherVehicleYear
//                 } : null,
//                 Insurance = app.Insurance != null ? new VehicleLoanInsuranceDto
//                 {
//                     InsCompanyNaav = app.Insurance.InsCompanyNaav,
//                     InsAddress = app.Insurance.InsAddress,
//                     InsPolicy = app.Insurance.InsPolicy,
//                     InsDurFrom = app.Insurance.InsDurFrom,
//                     InsDurTo = app.Insurance.InsDurTo,
//                     InsAmount = app.Insurance.InsAmount,
//                     InsPremium = app.Insurance.InsPremium,
//                     OldKimat = app.Insurance.OldKimat,
//                     OldAdvance = app.Insurance.OldAdvance,
//                     OldShillak = app.Insurance.OldShillak,
//                     OldValuationPrice = app.Insurance.OldValuationPrice,
//                     OldDepositYes = app.Insurance.OldDepositYes,
//                     OldDepositAmt = app.Insurance.OldDepositAmt,
//                     LifeInsCompany = app.Insurance.LifeInsCompany,
//                     LifeInsAddress = app.Insurance.LifeInsAddress,
//                     LifeInsPolicy = app.Insurance.LifeInsPolicy,
//                     LifeInsDurFrom = app.Insurance.LifeInsDurFrom,
//                     LifeInsDurTo = app.Insurance.LifeInsDurTo,
//                     LifeInsAmount = app.Insurance.LifeInsAmount,
//                     LifeInsPremium = app.Insurance.LifeInsPremium,
//                     LifeInsPremiumType = app.Insurance.LifeInsPremiumType,
//                     LifeInsLoanYes = app.Insurance.LifeInsLoanYes,
//                     LifeInsLoanBank = app.Insurance.LifeInsLoanBank,
//                     LifeInsLoanAmount = app.Insurance.LifeInsLoanAmount,
//                     LifeInsLoanDate = app.Insurance.LifeInsLoanDate,
//                     LifeInsLoanBalance = app.Insurance.LifeInsLoanBalance
//                 } : null,
//                 RawJson = app.RawJson,
//                 CreatedAt = app.CreatedAt,
//                 UpdatedAt = app.UpdatedAt
//             };
//             return dto;
//         }
//     }
// }

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using TushGptBackend.Data;
using TushGptBackend.Dtos.VehicleLoan;
using TushGptBackend.Models;
using TushGptBackend.Services;

namespace TushGptBackend.Controllers
{
    [ApiController]
    [Route("api/vehicle-loan")]
    [Authorize]
    public class VehicleLoanController : ControllerBase
    {
        private readonly AppDbContext _db;
       
        public VehicleLoanController(AppDbContext db, AuditService audit)
        {
            _db = db;
        }

        // ── Helper: get ClientCode from JWT ────────────────────────────────
        private string GetClientCode() =>
            HttpContext.Items["ClientCode"]?.ToString() ?? "";

        // ══════════════════════════════════════════════════════════════════
        // POST /api/vehicle-loan/draft
        // ══════════════════════════════════════════════════════════════════
        [HttpPost("draft")]
        public async Task<IActionResult> SaveDraft([FromBody] VehicleLoanDraftDto dto)
        {
            var clientCode = GetClientCode();
            var app = BuildApplication(dto, clientCode, "DRAFT");
            _db.VehicleLoanApplications.Add(app);
            await _db.SaveChangesAsync();
            return Ok(new { success = true, id = app.Id, message = "Draft saved successfully." });
        }

        // ══════════════════════════════════════════════════════════════════
        // PUT /api/vehicle-loan/draft/{id}
        // ══════════════════════════════════════════════════════════════════
        [HttpPut("draft/{id}")]
        public async Task<IActionResult> UpdateDraft(int id, [FromBody] VehicleLoanDraftDto dto)
        {
            var clientCode = GetClientCode();
            var existing = await _db.VehicleLoanApplications
                .Include(a => a.Borrower)
                .Include(a => a.Guarantors)          // FIX: was Guarantor1 + Guarantor2
                .Include(a => a.ExtraGuarantors)
                .Include(a => a.NewVehicle)
                .Include(a => a.OldVehicle)
                .Include(a => a.Insurance)
                .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

            if (existing == null)
                return NotFound(new { success = false, message = "Draft not found." });

            if (existing.Status != "DRAFT")
                return BadRequest(new { success = false, message = "Only DRAFT applications can be updated." });

            RemoveChildRecords(existing);
            await _db.SaveChangesAsync();

            MapBasicFields(existing, dto);
            existing.UpdatedAt = DateTime.UtcNow;
            AddChildRecords(existing, dto);

            await _db.SaveChangesAsync();
            return Ok(new { success = true, id = existing.Id, message = "Draft updated." });
        }

        // ══════════════════════════════════════════════════════════════════
        // POST /api/vehicle-loan/submit
        // ══════════════════════════════════════════════════════════════════
        [HttpPost("submit")]
        public async Task<IActionResult> Submit([FromBody] VehicleLoanSubmitDto dto)
        {
            var clientCode = GetClientCode();
            var app = BuildApplication(dto, clientCode, "SUBMITTED");
            _db.VehicleLoanApplications.Add(app);
            await _db.SaveChangesAsync();
            return Ok(new { success = true, id = app.Id, message = "Application submitted successfully." });
        }

        // ══════════════════════════════════════════════════════════════════
        // POST /api/vehicle-loan/submit/{draftId}
        // ══════════════════════════════════════════════════════════════════
        [HttpPost("submit/{draftId}")]
        public async Task<IActionResult> SubmitDraft(int draftId, [FromBody] VehicleLoanSubmitDto dto)
        {
            var clientCode = GetClientCode();
            var existing = await _db.VehicleLoanApplications
                .Include(a => a.Borrower)
                .Include(a => a.Guarantors)          // FIX: was Guarantor1 + Guarantor2
                .Include(a => a.ExtraGuarantors)
                .Include(a => a.NewVehicle)
                .Include(a => a.OldVehicle)
                .Include(a => a.Insurance)
                .FirstOrDefaultAsync(a => a.Id == draftId && a.ClientCode == clientCode);

            if (existing == null)
                return NotFound(new { success = false, message = "Draft not found." });

            RemoveChildRecords(existing);
            await _db.SaveChangesAsync();

            MapBasicFields(existing, dto);
            existing.Status = "SUBMITTED";
            existing.UpdatedAt = DateTime.UtcNow;
            AddChildRecords(existing, dto);

            await _db.SaveChangesAsync();
            return Ok(new { success = true, id = existing.Id, message = "Application submitted successfully." });
        }

        // ══════════════════════════════════════════════════════════════════
        // GET /api/vehicle-loan
        // ══════════════════════════════════════════════════════════════════
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? status,
            [FromQuery] string? search,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            var clientCode = GetClientCode();
            var query = _db.VehicleLoanApplications
                .Include(a => a.Borrower)
                .Where(a => a.ClientCode == clientCode)
                .AsQueryable();

            if (!string.IsNullOrEmpty(status))
                query = query.Where(a => a.Status == status.ToUpper());

            if (!string.IsNullOrEmpty(search))
                query = query.Where(a =>
                    (a.ArjdarNaav != null && a.ArjdarNaav.Contains(search)) ||
                    (a.KarjKhate != null && a.KarjKhate.Contains(search)) ||
                    (a.SaCra != null && a.SaCra.Contains(search)));

            var total = await query.CountAsync();
            var items = await query
                .OrderByDescending(a => a.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(a => new VehicleLoanListItemDto
                {
                    Id = a.Id,
                    ClientCode = a.ClientCode,
                    ArjdarNaav = a.ArjdarNaav,
                    KarjRakkam = a.KarjRakkam,
                    Shakha = a.Shakha,
                    Status = a.Status,
                    Dinank = a.Dinank,
                    CreatedAt = a.CreatedAt,
                    UpdatedAt = a.UpdatedAt,
                    BorrowerMobile = a.Borrower != null ? a.Borrower.Mobile : null
                })
                .ToListAsync();

            return Ok(new
            {
                success = true,
                total,
                page,
                pageSize,
                totalPages = (int)Math.Ceiling(total / (double)pageSize),
                data = items
            });
        }

        // ══════════════════════════════════════════════════════════════════
        // GET /api/vehicle-loan/{id}
        // ══════════════════════════════════════════════════════════════════
        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var clientCode = GetClientCode();
            var app = await _db.VehicleLoanApplications
                .Include(a => a.Borrower)
                .Include(a => a.Guarantors)          // FIX: was Guarantor1 + Guarantor2
                .Include(a => a.ExtraGuarantors)
                .Include(a => a.NewVehicle)
                .Include(a => a.OldVehicle)
                .Include(a => a.Insurance)
                .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

            if (app == null)
                return NotFound(new { success = false, message = "Application not found." });

            return Ok(new { success = true, data = MapToDetailDto(app) });
        }

        // ══════════════════════════════════════════════════════════════════
        // PATCH /api/vehicle-loan/{id}/status
        // ══════════════════════════════════════════════════════════════════
        [HttpPatch("{id}/status")]
        public async Task<IActionResult> UpdateStatus(int id, [FromBody] VehicleLoanStatusDto dto)
        {
            var clientCode = GetClientCode();
            var app = await _db.VehicleLoanApplications
                .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

            if (app == null)
                return NotFound(new { success = false, message = "Application not found." });

            var allowed = new[] { "SUBMITTED", "UNDER_REVIEW", "APPROVED", "REJECTED", "DISBURSED" };
            if (!allowed.Contains(dto.Status.ToUpper()))
                return BadRequest(new { success = false, message = $"Invalid status. Allowed: {string.Join(", ", allowed)}" });

            app.Status = dto.Status.ToUpper();
            app.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            return Ok(new { success = true, message = $"Status updated to {dto.Status}." });
        }

        // ══════════════════════════════════════════════════════════════════
        // DELETE /api/vehicle-loan/{id}
        // ══════════════════════════════════════════════════════════════════
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var clientCode = GetClientCode();
            var app = await _db.VehicleLoanApplications
                .Include(a => a.Borrower)
                .Include(a => a.Guarantors)          // FIX: was Guarantor1 + Guarantor2
                .Include(a => a.ExtraGuarantors)
                .Include(a => a.NewVehicle)
                .Include(a => a.OldVehicle)
                .Include(a => a.Insurance)
                .FirstOrDefaultAsync(a => a.Id == id && a.ClientCode == clientCode);

            if (app == null)
                return NotFound(new { success = false, message = "Application not found." });

            if (app.Status != "DRAFT")
                return BadRequest(new { success = false, message = "Only DRAFT applications can be deleted." });

            _db.VehicleLoanApplications.Remove(app);
            await _db.SaveChangesAsync();
            return Ok(new { success = true, message = "Draft deleted." });
        }

        // ══════════════════════════════════════════════════════════════════
        // GET /api/vehicle-loan/stats
        // ══════════════════════════════════════════════════════════════════
        [HttpGet("stats")]
        public async Task<IActionResult> GetStats()
        {
            var clientCode = GetClientCode();
            var stats = await _db.VehicleLoanApplications
                .Where(a => a.ClientCode == clientCode)
                .GroupBy(a => a.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();

            var total = await _db.VehicleLoanApplications.CountAsync(a => a.ClientCode == clientCode);
            return Ok(new { success = true, total, stats });
        }

        // ══════════════════════════════════════════════════════════════════
        // GET /api/vehicle-loan/{id}/raw-json
        // ══════════════════════════════════════════════════════════════════
        [HttpGet("{id}/raw-json")]
        public async Task<IActionResult> GetRawJson(int id)
        {
            var clientCode = GetClientCode();
            var app = await _db.VehicleLoanApplications
                .Where(a => a.Id == id && a.ClientCode == clientCode)
                .Select(a => new { a.Id, a.RawJson, a.Status })
                .FirstOrDefaultAsync();

            if (app == null)
                return NotFound(new { success = false, message = "Application not found." });

            return Ok(new { success = true, id = app.Id, status = app.Status, rawJson = app.RawJson });
        }

        // ══════════════════════════════════════════════════════════════════
        // GET /api/vehicle-loan/search
        // ══════════════════════════════════════════════════════════════════
        [HttpGet("search")]
        public async Task<IActionResult> Search([FromQuery] string q, [FromQuery] int limit = 10)
        {
            if (string.IsNullOrWhiteSpace(q))
                return BadRequest(new { success = false, message = "Query is required." });

            var clientCode = GetClientCode();
            var results = await _db.VehicleLoanApplications
                .Include(a => a.Borrower)
                .Include(a => a.OldVehicle)
                .Where(a => a.ClientCode == clientCode && (
                    (a.ArjdarNaav != null && a.ArjdarNaav.Contains(q)) ||
                    (a.KarjKhate != null && a.KarjKhate.Contains(q)) ||
                    (a.SaCra != null && a.SaCra.Contains(q)) ||
                    (a.Borrower != null && a.Borrower.Mobile != null && a.Borrower.Mobile.Contains(q)) ||
                    (a.OldVehicle != null && a.OldVehicle.VehicleNo != null && a.OldVehicle.VehicleNo.Contains(q))
                ))
                .OrderByDescending(a => a.CreatedAt)
                .Take(limit)
                .Select(a => new VehicleLoanListItemDto
                {
                    Id = a.Id,
                    ClientCode = a.ClientCode,
                    ArjdarNaav = a.ArjdarNaav,
                    KarjRakkam = a.KarjRakkam,
                    Shakha = a.Shakha,
                    Status = a.Status,
                    Dinank = a.Dinank,
                    CreatedAt = a.CreatedAt,
                    UpdatedAt = a.UpdatedAt,
                    BorrowerMobile = a.Borrower != null ? a.Borrower.Mobile : null
                })
                .ToListAsync();

            return Ok(new { success = true, count = results.Count, data = results });
        }

        // ══════════════════════════════════════════════════════════════════
        // PRIVATE HELPERS
        // ══════════════════════════════════════════════════════════════════
        private VehicleLoanApplication BuildApplication(VehicleLoanSubmitDto dto, string clientCode, string status)
        {
            var app = new VehicleLoanApplication { ClientCode = clientCode, Status = status };
            MapBasicFields(app, dto);
            AddChildRecords(app, dto);
            return app;
        }

        private void MapBasicFields(VehicleLoanApplication app, VehicleLoanSubmitDto dto)
        {
            app.Dinank = dto.Dinank;
            app.SaCra = dto.SaCra;
            app.KarjKhate = dto.KarjKhate;
            app.Shakha = dto.Shakha;
            app.ArjdarNaav = dto.ArjdarNaav;
            app.ArjdarVay = dto.ArjdarVay;
            app.KarjRakkam = dto.KarjRakkam;
            app.Akshari = dto.Akshari;
            app.ParatfedKalavadhi = dto.ParatfedKalavadhi;
            app.PahilaHapta = dto.PahilaHapta;
            app.Tarikh = dto.Tarikh;
            app.Karan = dto.Karan;
            app.Vaivahik = dto.Vaivahik;
            app.Avalambun = dto.Avalambun;
            app.Jameen1Naav = dto.Jameen1Naav;
            app.Jameen1Vay = dto.Jameen1Vay;
            app.Jameen2Naav = dto.Jameen2Naav;
            app.Jameen2Vay = dto.Jameen2Vay;
            app.Jameen3Naav = dto.Jameen3Naav;
            app.Jameen3Vay = dto.Jameen3Vay;
            app.RawJson = dto.RawJson;
        }

        private void AddChildRecords(VehicleLoanApplication app, VehicleLoanSubmitDto dto)
        {
            // Borrower
            if (dto.Borrower != null)
                app.Borrower = MapPerson<VehicleLoanBorrower>(dto.Borrower);

            // Guarantor 1 — stored in Guarantors collection with GuarantorNumber = 1
            if (dto.Guarantor1 != null)
            {
                var g1 = MapPerson<VehicleLoanGuarantor>(dto.Guarantor1);
                g1.GuarantorNumber = 1;
                app.Guarantors.Add(g1);
            }

            // Guarantor 2 — stored in Guarantors collection with GuarantorNumber = 2
            if (dto.Guarantor2 != null)
            {
                var g2 = MapPerson<VehicleLoanGuarantor>(dto.Guarantor2);
                g2.GuarantorNumber = 2;
                app.Guarantors.Add(g2);
            }

            // Extra Guarantors
            if (dto.ExtraGuarantors != null)
            {
                int gNum = 3;
                foreach (var eg in dto.ExtraGuarantors)
                {
                    var extra = MapPerson<VehicleLoanExtraGuarantor>(eg);
                    extra.FrontendId = eg.FrontendId;
                    extra.GuarantorNumber = eg.GuarantorNumber > 0 ? eg.GuarantorNumber : gNum;
                    app.ExtraGuarantors.Add(extra);
                    gNum++;
                }
            }

            // New Vehicle
            if (dto.NewVehicle != null)
            {
                app.NewVehicle = new VehicleLoanNewVehicle
                {
                    VahanaVapar = dto.NewVehicle.VahanaVapar,
                    CompanyNaav = dto.NewVehicle.CompanyNaav,
                    VahanaPrakar = dto.NewVehicle.VahanaPrakar,
                    NirmitVarsh = dto.NewVehicle.NirmitVarsh,
                    Model = dto.NewVehicle.Model,
                    FuelType = dto.NewVehicle.FuelType,
                    DealerNaav = dto.NewVehicle.DealerNaav,
                    DealerPatta = dto.NewVehicle.DealerPatta,
                    DealerMobile = dto.NewVehicle.DealerMobile,
                    DealerTel = dto.NewVehicle.DealerTel,
                    DealerEmail = dto.NewVehicle.DealerEmail,
                    Kimat = dto.NewVehicle.Kimat,
                    Booking = dto.NewVehicle.Booking,
                    Shillak = dto.NewVehicle.Shillak,
                    DepositYes = dto.NewVehicle.DepositYes,
                    DepositAmt = dto.NewVehicle.DepositAmt,
                    ParkingThikan = dto.NewVehicle.ParkingThikan,
                    PermitNo = dto.NewVehicle.PermitNo,
                    PermitRenew = dto.NewVehicle.PermitRenew,
                    OtherVehicleYes = dto.NewVehicle.OtherVehicleYes,
                    OtherVehicleNo = dto.NewVehicle.OtherVehicleNo,
                    OtherVehicleType = dto.NewVehicle.OtherVehicleType,
                    OtherVehicleModel = dto.NewVehicle.OtherVehicleModel,
                    OtherVehicleYear = dto.NewVehicle.OtherVehicleYear
                };
            }

            // Old Vehicle
            if (dto.OldVehicle != null)
            {
                app.OldVehicle = new VehicleLoanOldVehicle
                {
                    VahanaVapar = dto.OldVehicle.VahanaVapar,
                    DealerNaav = dto.OldVehicle.DealerNaav,
                    DealerPatta = dto.OldVehicle.DealerPatta,
                    DealerMobile = dto.OldVehicle.DealerMobile,
                    DealerTel = dto.OldVehicle.DealerTel,
                    DealerEmail = dto.OldVehicle.DealerEmail,
                    CompanyNaav = dto.OldVehicle.CompanyNaav,
                    VehicleNo = dto.OldVehicle.VehicleNo,
                    RTO = dto.OldVehicle.RTO,
                    VahanaPrakar = dto.OldVehicle.VahanaPrakar,
                    NirmitVarsh = dto.OldVehicle.NirmitVarsh,
                    EngineNo = dto.OldVehicle.EngineNo,
                    ChassisNo = dto.OldVehicle.ChassisNo,
                    Model = dto.OldVehicle.Model,
                    FuelType = dto.OldVehicle.FuelType,
                    FitnessNo = dto.OldVehicle.FitnessNo,
                    FitnessRenew = dto.OldVehicle.FitnessRenew,
                    ParkingThikan = dto.OldVehicle.ParkingThikan,
                    PermitNo = dto.OldVehicle.PermitNo,
                    PermitArea = dto.OldVehicle.PermitArea,
                    PermitRenewDate = dto.OldVehicle.PermitRenewDate,
                    PermitFrom = dto.OldVehicle.PermitFrom,
                    PermitTo = dto.OldVehicle.PermitTo,
                    RoadTax = dto.OldVehicle.RoadTax,
                    RoadTaxPeriod = dto.OldVehicle.RoadTaxPeriod,
                    OtherVehicleYes = dto.OldVehicle.OtherVehicleYes,
                    OtherVehicleNo = dto.OldVehicle.OtherVehicleNo,
                    OtherVehicleType = dto.OldVehicle.OtherVehicleType,
                    OtherVehicleModel = dto.OldVehicle.OtherVehicleModel,
                    OtherVehicleYear = dto.OldVehicle.OtherVehicleYear
                };
            }

            // Insurance
            if (dto.Insurance != null)
            {
                app.Insurance = new VehicleLoanInsurance
                {
                    InsCompanyNaav = dto.Insurance.InsCompanyNaav,
                    InsAddress = dto.Insurance.InsAddress,
                    InsPolicy = dto.Insurance.InsPolicy,
                    InsDurFrom = dto.Insurance.InsDurFrom,
                    InsDurTo = dto.Insurance.InsDurTo,
                    InsAmount = dto.Insurance.InsAmount,
                    InsPremium = dto.Insurance.InsPremium,
                    OldKimat = dto.Insurance.OldKimat,
                    OldAdvance = dto.Insurance.OldAdvance,
                    OldShillak = dto.Insurance.OldShillak,
                    OldValuationPrice = dto.Insurance.OldValuationPrice,
                    OldDepositYes = dto.Insurance.OldDepositYes,
                    OldDepositAmt = dto.Insurance.OldDepositAmt,
                    LifeInsCompany = dto.Insurance.LifeInsCompany,
                    LifeInsAddress = dto.Insurance.LifeInsAddress,
                    LifeInsPolicy = dto.Insurance.LifeInsPolicy,
                    LifeInsDurFrom = dto.Insurance.LifeInsDurFrom,
                    LifeInsDurTo = dto.Insurance.LifeInsDurTo,
                    LifeInsAmount = dto.Insurance.LifeInsAmount,
                    LifeInsPremium = dto.Insurance.LifeInsPremium,
                    LifeInsPremiumType = dto.Insurance.LifeInsPremiumType,
                    LifeInsLoanYes = dto.Insurance.LifeInsLoanYes,
                    LifeInsLoanBank = dto.Insurance.LifeInsLoanBank,
                    LifeInsLoanAmount = dto.Insurance.LifeInsLoanAmount,
                    LifeInsLoanDate = dto.Insurance.LifeInsLoanDate,
                    LifeInsLoanBalance = dto.Insurance.LifeInsLoanBalance
                };
            }
        }

        // FIX: RemoveChildRecords now uses Guarantors collection instead of Guarantor1/Guarantor2
        private void RemoveChildRecords(VehicleLoanApplication app)
        {
            if (app.Borrower != null)
                _db.VehicleLoanBorrowers.Remove(app.Borrower);

            if (app.Guarantors?.Any() == true)
                _db.VehicleLoanGuarantors.RemoveRange(app.Guarantors);

            if (app.ExtraGuarantors?.Any() == true)
                _db.VehicleLoanExtraGuarantors.RemoveRange(app.ExtraGuarantors);

            if (app.NewVehicle != null)
                _db.VehicleLoanNewVehicles.Remove(app.NewVehicle);

            if (app.OldVehicle != null)
                _db.VehicleLoanOldVehicles.Remove(app.OldVehicle);

            if (app.Insurance != null)
                _db.VehicleLoanInsurances.Remove(app.Insurance);
        }

        private T MapPerson<T>(VehicleLoanPersonDto dto) where T : VehicleLoanPersonBase, new()
        {
            return new T
            {
                Photo = dto.Photo,
                Naav = dto.Naav,
                Vay = dto.Vay,
                SabasadNo = dto.SabasadNo,
                Shares = dto.Shares,
                SharesRakkam = dto.SharesRakkam,
                VadilNaav = dto.VadilNaav,
                VadilVay = dto.VadilVay,
                AaiNaav = dto.AaiNaav,
                AaiVay = dto.AaiVay,
                Patta = dto.Patta,
                PinKod = dto.PinKod,
                Durdhvani = dto.Durdhvani,
                Mobile = dto.Mobile,
                Email = dto.Email,
                JageSwaarupJson = dto.JageSwaarup != null
                    ? JsonSerializer.Serialize(dto.JageSwaarup)
                    : null,
                Kalavadhi_m = dto.Kalavadhi_m,
                Kalavadhi_v = dto.Kalavadhi_v,
                Vaivahik = dto.Vaivahik,
                Avalambun = dto.Avalambun,
                Company = dto.Company,
                CompanyPatta = dto.CompanyPatta,
                CompanyPin = dto.CompanyPin,
                CompanyTel = dto.CompanyTel,
                CompanyMobile = dto.CompanyMobile,
                CompanyEmail = dto.CompanyEmail,
                Vibhag = dto.Vibhag,
                Hudda = dto.Hudda,
                EmpCode = dto.EmpCode,
                Karj_m = dto.Karj_m,
                Karj_v = dto.Karj_v,
                Seva = dto.Seva,
                MonthlyVetan = dto.MonthlyVetan,
                Kapat = dto.Kapat,
                Niwal = dto.Niwal,
                Vaarshik = dto.Vaarshik,
                Kharcha = dto.Kharcha,
                NiwalVaarshik = dto.NiwalVaarshik,
                Kutumb = dto.Kutumb,
                KutumbType = dto.KutumbType,
                ShetiNaav = dto.ShetiNaav,
                ShetiNaate = dto.ShetiNaate,
                GaavMukkam = dto.GaavMukkam,
                GaavPost = dto.GaavPost,
                GaavTaluka = dto.GaavTaluka,
                GaavJilha = dto.GaavJilha,
                GaavRajya = dto.GaavRajya,
                GaavPin = dto.GaavPin,
                GaavDurdhvani = dto.GaavDurdhvani,
                GaavMobile = dto.GaavMobile,
                PurvKarjPrakar = dto.PurvKarjPrakar,
                PurvKhate = dto.PurvKhate,
                PurvRakkam = dto.PurvRakkam,
                PurvDin1 = dto.PurvDin1,
                PurvDin2 = dto.PurvDin2,
                Jam94aKarjdarNaav = dto.Jam94aKarjdarNaav,
                Jam94aPrakar = dto.Jam94aPrakar,
                Jam94aKhate = dto.Jam94aKhate,
                Jam94aRakkam = dto.Jam94aRakkam,
                Jam94aDin1 = dto.Jam94aDin1,
                Jam94aDin2 = dto.Jam94aDin2,
                Jam94bKarjdarNaav = dto.Jam94bKarjdarNaav,
                Jam94bPrakar = dto.Jam94bPrakar,
                Jam94bKhate = dto.Jam94bKhate,
                Jam94bRakkam = dto.Jam94bRakkam,
                Jam94bDin1 = dto.Jam94bDin1,
                Jam94bDin2 = dto.Jam94bDin2,
                Kutumb95Naav = dto.Kutumb95Naav,
                Kutumb95Prakar = dto.Kutumb95Prakar,
                Kutumb95Khate = dto.Kutumb95Khate,
                Kutumb95Rakkam = dto.Kutumb95Rakkam,
                Kutumb95Din1 = dto.Kutumb95Din1,
                Kutumb95Din2 = dto.Kutumb95Din2,
                Bank96Naav = dto.Bank96Naav,
                Bank96Shakha = dto.Bank96Shakha,
                Bank96Prakar = dto.Bank96Prakar,
                Bank96Khate = dto.Bank96Khate,
                Bank96Rakkam = dto.Bank96Rakkam,
                Bank96Din1 = dto.Bank96Din1,
                Bank96Din2 = dto.Bank96Din2,
                Dinank = dto.Dinank,
                Thikan = dto.Thikan
            };
        }

        private VehicleLoanPersonDto MapPersonToDto(VehicleLoanPersonBase? p)
        {
            if (p == null) return new VehicleLoanPersonDto();
            return new VehicleLoanPersonDto
            {
                Photo = p.Photo,
                Naav = p.Naav,
                Vay = p.Vay,
                SabasadNo = p.SabasadNo,
                Shares = p.Shares,
                SharesRakkam = p.SharesRakkam,
                VadilNaav = p.VadilNaav,
                VadilVay = p.VadilVay,
                AaiNaav = p.AaiNaav,
                AaiVay = p.AaiVay,
                Patta = p.Patta,
                PinKod = p.PinKod,
                Durdhvani = p.Durdhvani,
                Mobile = p.Mobile,
                Email = p.Email,
                JageSwaarup = p.JageSwaarupJson != null
                    ? JsonSerializer.Deserialize<List<string>>(p.JageSwaarupJson)
                    : null,
                Kalavadhi_m = p.Kalavadhi_m,
                Kalavadhi_v = p.Kalavadhi_v,
                Vaivahik = p.Vaivahik,
                Avalambun = p.Avalambun,
                Company = p.Company,
                CompanyPatta = p.CompanyPatta,
                CompanyPin = p.CompanyPin,
                CompanyTel = p.CompanyTel,
                CompanyMobile = p.CompanyMobile,
                CompanyEmail = p.CompanyEmail,
                Vibhag = p.Vibhag,
                Hudda = p.Hudda,
                EmpCode = p.EmpCode,
                Karj_m = p.Karj_m,
                Karj_v = p.Karj_v,
                Seva = p.Seva,
                MonthlyVetan = p.MonthlyVetan,
                Kapat = p.Kapat,
                Niwal = p.Niwal,
                Vaarshik = p.Vaarshik,
                Kharcha = p.Kharcha,
                NiwalVaarshik = p.NiwalVaarshik,
                Kutumb = p.Kutumb,
                KutumbType = p.KutumbType,
                ShetiNaav = p.ShetiNaav,
                ShetiNaate = p.ShetiNaate,
                GaavMukkam = p.GaavMukkam,
                GaavPost = p.GaavPost,
                GaavTaluka = p.GaavTaluka,
                GaavJilha = p.GaavJilha,
                GaavRajya = p.GaavRajya,
                GaavPin = p.GaavPin,
                GaavDurdhvani = p.GaavDurdhvani,
                GaavMobile = p.GaavMobile,
                PurvKarjPrakar = p.PurvKarjPrakar,
                PurvKhate = p.PurvKhate,
                PurvRakkam = p.PurvRakkam,
                PurvDin1 = p.PurvDin1,
                PurvDin2 = p.PurvDin2,
                Jam94aKarjdarNaav = p.Jam94aKarjdarNaav,
                Jam94aPrakar = p.Jam94aPrakar,
                Jam94aKhate = p.Jam94aKhate,
                Jam94aRakkam = p.Jam94aRakkam,
                Jam94aDin1 = p.Jam94aDin1,
                Jam94aDin2 = p.Jam94aDin2,
                Jam94bKarjdarNaav = p.Jam94bKarjdarNaav,
                Jam94bPrakar = p.Jam94bPrakar,
                Jam94bKhate = p.Jam94bKhate,
                Jam94bRakkam = p.Jam94bRakkam,
                Jam94bDin1 = p.Jam94bDin1,
                Jam94bDin2 = p.Jam94bDin2,
                Kutumb95Naav = p.Kutumb95Naav,
                Kutumb95Prakar = p.Kutumb95Prakar,
                Kutumb95Khate = p.Kutumb95Khate,
                Kutumb95Rakkam = p.Kutumb95Rakkam,
                Kutumb95Din1 = p.Kutumb95Din1,
                Kutumb95Din2 = p.Kutumb95Din2,
                Bank96Naav = p.Bank96Naav,
                Bank96Shakha = p.Bank96Shakha,
                Bank96Prakar = p.Bank96Prakar,
                Bank96Khate = p.Bank96Khate,
                Bank96Rakkam = p.Bank96Rakkam,
                Bank96Din1 = p.Bank96Din1,
                Bank96Din2 = p.Bank96Din2,
                Dinank = p.Dinank,
                Thikan = p.Thikan
            };
        }

        private VehicleLoanDetailDto MapToDetailDto(VehicleLoanApplication app)
        {
            // Guarantor1 and Guarantor2 resolved via [NotMapped] computed props on the model
            var dto = new VehicleLoanDetailDto
            {
                Id = app.Id,
                ClientCode = app.ClientCode,
                Status = app.Status,
                Dinank = app.Dinank,
                SaCra = app.SaCra,
                KarjKhate = app.KarjKhate,
                Shakha = app.Shakha,
                ArjdarNaav = app.ArjdarNaav,
                ArjdarVay = app.ArjdarVay,
                KarjRakkam = app.KarjRakkam,
                Akshari = app.Akshari,
                ParatfedKalavadhi = app.ParatfedKalavadhi,
                PahilaHapta = app.PahilaHapta,
                Tarikh = app.Tarikh,
                Karan = app.Karan,
                Vaivahik = app.Vaivahik,
                Avalambun = app.Avalambun,
                Jameen1Naav = app.Jameen1Naav,
                Jameen1Vay = app.Jameen1Vay,
                Jameen2Naav = app.Jameen2Naav,
                Jameen2Vay = app.Jameen2Vay,
                Jameen3Naav = app.Jameen3Naav,
                Jameen3Vay = app.Jameen3Vay,
                Borrower = MapPersonToDto(app.Borrower),
                Guarantor1 = MapPersonToDto(app.Guarantor1),  // uses [NotMapped] computed prop
                Guarantor2 = MapPersonToDto(app.Guarantor2),  // uses [NotMapped] computed prop
                ExtraGuarantors = app.ExtraGuarantors?.Select(eg =>
                {
                    var d = MapPersonToDto(eg);
                    return new VehicleLoanExtraGuarantorDto
                    {
                        FrontendId = eg.FrontendId,
                        GuarantorNumber = eg.GuarantorNumber,
                        Photo = d.Photo, Naav = d.Naav, Vay = d.Vay,
                        SabasadNo = d.SabasadNo, Shares = d.Shares, SharesRakkam = d.SharesRakkam,
                        VadilNaav = d.VadilNaav, VadilVay = d.VadilVay,
                        AaiNaav = d.AaiNaav, AaiVay = d.AaiVay,
                        Patta = d.Patta, PinKod = d.PinKod, Durdhvani = d.Durdhvani,
                        Mobile = d.Mobile, Email = d.Email, JageSwaarup = d.JageSwaarup,
                        Kalavadhi_m = d.Kalavadhi_m, Kalavadhi_v = d.Kalavadhi_v,
                        Vaivahik = d.Vaivahik, Avalambun = d.Avalambun,
                        Company = d.Company, CompanyPatta = d.CompanyPatta,
                        MonthlyVetan = d.MonthlyVetan, Niwal = d.Niwal,
                        Bank96Naav = d.Bank96Naav, Bank96Rakkam = d.Bank96Rakkam
                    };
                }).ToList(),
                NewVehicle = app.NewVehicle != null ? new VehicleLoanNewVehicleDto
                {
                    VahanaVapar = app.NewVehicle.VahanaVapar,
                    CompanyNaav = app.NewVehicle.CompanyNaav,
                    VahanaPrakar = app.NewVehicle.VahanaPrakar,
                    NirmitVarsh = app.NewVehicle.NirmitVarsh,
                    Model = app.NewVehicle.Model,
                    FuelType = app.NewVehicle.FuelType,
                    DealerNaav = app.NewVehicle.DealerNaav,
                    DealerPatta = app.NewVehicle.DealerPatta,
                    DealerMobile = app.NewVehicle.DealerMobile,
                    DealerTel = app.NewVehicle.DealerTel,
                    DealerEmail = app.NewVehicle.DealerEmail,
                    Kimat = app.NewVehicle.Kimat,
                    Booking = app.NewVehicle.Booking,
                    Shillak = app.NewVehicle.Shillak,
                    DepositYes = app.NewVehicle.DepositYes,
                    DepositAmt = app.NewVehicle.DepositAmt,
                    ParkingThikan = app.NewVehicle.ParkingThikan,
                    PermitNo = app.NewVehicle.PermitNo,
                    PermitRenew = app.NewVehicle.PermitRenew,
                    OtherVehicleYes = app.NewVehicle.OtherVehicleYes,
                    OtherVehicleNo = app.NewVehicle.OtherVehicleNo,
                    OtherVehicleType = app.NewVehicle.OtherVehicleType,
                    OtherVehicleModel = app.NewVehicle.OtherVehicleModel,
                    OtherVehicleYear = app.NewVehicle.OtherVehicleYear
                } : null,
                OldVehicle = app.OldVehicle != null ? new VehicleLoanOldVehicleDto
                {
                    VahanaVapar = app.OldVehicle.VahanaVapar,
                    DealerNaav = app.OldVehicle.DealerNaav,
                    DealerPatta = app.OldVehicle.DealerPatta,
                    DealerMobile = app.OldVehicle.DealerMobile,
                    DealerTel = app.OldVehicle.DealerTel,
                    DealerEmail = app.OldVehicle.DealerEmail,
                    CompanyNaav = app.OldVehicle.CompanyNaav,
                    VehicleNo = app.OldVehicle.VehicleNo,
                    RTO = app.OldVehicle.RTO,
                    VahanaPrakar = app.OldVehicle.VahanaPrakar,
                    NirmitVarsh = app.OldVehicle.NirmitVarsh,
                    EngineNo = app.OldVehicle.EngineNo,
                    ChassisNo = app.OldVehicle.ChassisNo,
                    Model = app.OldVehicle.Model,
                    FuelType = app.OldVehicle.FuelType,
                    FitnessNo = app.OldVehicle.FitnessNo,
                    FitnessRenew = app.OldVehicle.FitnessRenew,
                    ParkingThikan = app.OldVehicle.ParkingThikan,
                    PermitNo = app.OldVehicle.PermitNo,
                    PermitArea = app.OldVehicle.PermitArea,
                    PermitRenewDate = app.OldVehicle.PermitRenewDate,
                    PermitFrom = app.OldVehicle.PermitFrom,
                    PermitTo = app.OldVehicle.PermitTo,
                    RoadTax = app.OldVehicle.RoadTax,
                    RoadTaxPeriod = app.OldVehicle.RoadTaxPeriod,
                    OtherVehicleYes = app.OldVehicle.OtherVehicleYes,
                    OtherVehicleNo = app.OldVehicle.OtherVehicleNo,
                    OtherVehicleType = app.OldVehicle.OtherVehicleType,
                    OtherVehicleModel = app.OldVehicle.OtherVehicleModel,
                    OtherVehicleYear = app.OldVehicle.OtherVehicleYear
                } : null,
                Insurance = app.Insurance != null ? new VehicleLoanInsuranceDto
                {
                    InsCompanyNaav = app.Insurance.InsCompanyNaav,
                    InsAddress = app.Insurance.InsAddress,
                    InsPolicy = app.Insurance.InsPolicy,
                    InsDurFrom = app.Insurance.InsDurFrom,
                    InsDurTo = app.Insurance.InsDurTo,
                    InsAmount = app.Insurance.InsAmount,
                    InsPremium = app.Insurance.InsPremium,
                    OldKimat = app.Insurance.OldKimat,
                    OldAdvance = app.Insurance.OldAdvance,
                    OldShillak = app.Insurance.OldShillak,
                    OldValuationPrice = app.Insurance.OldValuationPrice,
                    OldDepositYes = app.Insurance.OldDepositYes,
                    OldDepositAmt = app.Insurance.OldDepositAmt,
                    LifeInsCompany = app.Insurance.LifeInsCompany,
                    LifeInsAddress = app.Insurance.LifeInsAddress,
                    LifeInsPolicy = app.Insurance.LifeInsPolicy,
                    LifeInsDurFrom = app.Insurance.LifeInsDurFrom,
                    LifeInsDurTo = app.Insurance.LifeInsDurTo,
                    LifeInsAmount = app.Insurance.LifeInsAmount,
                    LifeInsPremium = app.Insurance.LifeInsPremium,
                    LifeInsPremiumType = app.Insurance.LifeInsPremiumType,
                    LifeInsLoanYes = app.Insurance.LifeInsLoanYes,
                    LifeInsLoanBank = app.Insurance.LifeInsLoanBank,
                    LifeInsLoanAmount = app.Insurance.LifeInsLoanAmount,
                    LifeInsLoanDate = app.Insurance.LifeInsLoanDate,
                    LifeInsLoanBalance = app.Insurance.LifeInsLoanBalance
                } : null,
                RawJson = app.RawJson,
                CreatedAt = app.CreatedAt,
                UpdatedAt = app.UpdatedAt
            };
            return dto;
        }
    }
}