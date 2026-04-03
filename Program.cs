using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using TushGptBackend.Data;
using BCrypt.Net;
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(opt => {
        opt.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
        opt.JsonSerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString;
        opt.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        opt.JsonSerializerOptions.Converters.Add(new TushGptBackend.Utils.FlexibleStringConverter());
    });
builder.Services.AddHttpClient();

// RocketPay V4 Services
builder.Services.AddHttpClient<TushGptBackend.Services.RocketPayApiService>();
builder.Services.AddScoped<TushGptBackend.Services.MandateRepository>();
builder.Services.AddScoped<TushGptBackend.Services.InstallmentRepository>();

// Enterprise Services
builder.Services.AddScoped<TushGptBackend.Services.AuditService>();
builder.Services.AddScoped<TushGptBackend.Services.CreditService>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "TushGPT Backend API", Version = "v1" });
    
    // Add JWT Authentication to Swagger
    c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme. \r\n\r\n Enter 'Bearer' [space] and then your token in the text input below.\r\n\r\nExample: \"Bearer 12345abcdef\"",
        Name = "Authorization",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.Models.OpenApiSecurityScheme
            {
                Reference = new Microsoft.OpenApi.Models.OpenApiReference
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] { }
        }
    });
});

// DB Context Setup
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

// JWT Authentication Setup
var keyStr = builder.Configuration["JwtSettings:Secret"] ?? "SuperSecretKeyWhichIsAtLeast32BytesLong#123!";
var key = Encoding.ASCII.GetBytes(keyStr);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(key),
            ValidateIssuer = false, // Setup for simple local dev
            ValidateAudience = false
        };
    });

// CORS Setup
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp",
        policy =>
        {
            policy.AllowAnyOrigin()
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
// Configure the HTTP request pipeline.
// Enable Swagger in all environments for easier deployment verification
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "TushGPT Backend API V1");
    c.RoutePrefix = "swagger"; // Explicitly set route prefix
});

app.UseRouting();

app.UseCors("AllowReactApp");

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

// Multi-tenant middleware: extracts ClientCode + Role from JWT
app.UseMiddleware<TushGptBackend.Middleware.TenantMiddleware>();

app.MapControllers();

// ── Startup Schema Migrations (safe, idempotent) ─────────────────────────────
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var conn = db.Database.GetDbConnection();
    await conn.OpenAsync();

    // Helper: runs ALTER TABLE ADD COLUMN only if column doesn't exist – moved to bottom of file

    // ── 1. CREATE NEW TABLES ──────────────────────────────────────────────────

    using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS `clients` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `client_code` VARCHAR(20) NOT NULL,
                `name` VARCHAR(150) NOT NULL,
                `email` VARCHAR(100) NULL,
                `phone` VARCHAR(20) NULL,
                `address` TEXT NULL,
                `is_active` TINYINT(1) DEFAULT 1,
                `created_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                UNIQUE KEY `ux_client_code` (`client_code`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `credit_wallet` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `client_code` VARCHAR(20) NOT NULL,
                `balance` DECIMAL(18,2) DEFAULT 0,
                `updated_at` DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
                UNIQUE KEY `ux_wallet_client` (`client_code`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `credit_transactions` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `client_code` VARCHAR(20) NOT NULL,
                `type` VARCHAR(10) NOT NULL,
                `amount` DECIMAL(18,2) NOT NULL,
                `balance_after` DECIMAL(18,2) NULL,
                `category` VARCHAR(100) NULL,
                `reference_id` VARCHAR(100) NULL,
                `description` VARCHAR(255) NULL,
                `created_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                INDEX `idx_ct_client` (`client_code`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `service_rates` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `client_code` VARCHAR(20) NOT NULL,
                `category` VARCHAR(100) NOT NULL,
                `rate` DECIMAL(10,2) NOT NULL,
                `effective_from` DATE NOT NULL,
                `created_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                INDEX `idx_sr_lookup` (`client_code`, `category`, `effective_from`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `audit_logs` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `client_code` VARCHAR(20) NULL,
                `user_id` INT NULL,
                `action` VARCHAR(100) NULL,
                `description` TEXT NULL,
                `ip_address` VARCHAR(50) NULL,
                `created_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                INDEX `idx_al_client` (`client_code`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `roles` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `role_name` VARCHAR(50) NOT NULL,
                `description` VARCHAR(255) NULL,
                `created_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                UNIQUE KEY `ux_role_name` (`role_name`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `permissions` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `permission_name` VARCHAR(100) NOT NULL,
                `description` VARCHAR(255) NULL,
                UNIQUE KEY `ux_perm_name` (`permission_name`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `user_roles` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `user_id` INT NULL,
                `role_id` INT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `role_permissions` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `role_id` INT NULL,
                `permission_id` INT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `verified_pans` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `pan_no` VARCHAR(20) NOT NULL,
                `name` VARCHAR(200) NOT NULL,
                `verified_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                `client_code` VARCHAR(20) NULL,
                `raw_response` TEXT NULL,
                INDEX `idx_pan_verified_at` (`verified_at`),
                INDEX `idx_pan_no` (`pan_no`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `verified_udyams` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `udyam_no` VARCHAR(30) NOT NULL,
                `name` VARCHAR(200) NOT NULL,
                `verified_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                `client_code` VARCHAR(20) NULL,
                `raw_response` TEXT NULL,
                INDEX `idx_udyam_verified_at` (`verified_at`),
                INDEX `idx_udyam_no` (`udyam_no`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `verified_gsts` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `gstin` VARCHAR(20) NOT NULL,
                `name` VARCHAR(200) NOT NULL,
                `verified_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                `client_code` VARCHAR(20) NULL,
                `raw_response` TEXT NULL,
                INDEX `idx_gst_verified_at` (`verified_at`),
                INDEX `idx_gstin` (`gstin`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `verified_passports` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `passport_no` VARCHAR(20) NOT NULL,
                `name` VARCHAR(200) NOT NULL,
                `dob` VARCHAR(20) NULL,
                `verified_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                `client_code` VARCHAR(20) NULL,
                `raw_response` TEXT NULL,
                INDEX `idx_passport_verified_at` (`verified_at`),
                INDEX `idx_passport_no` (`passport_no`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

            CREATE TABLE IF NOT EXISTS `verified_voters` (
                `id` INT AUTO_INCREMENT PRIMARY KEY,
                `voter_id` VARCHAR(30) NOT NULL,
                `name` VARCHAR(200) NOT NULL,
                `verified_at` DATETIME DEFAULT CURRENT_TIMESTAMP,
                `client_code` VARCHAR(20) NULL,
                `raw_response` TEXT NULL,
                INDEX `idx_voter_verified_at` (`verified_at`),
                INDEX `idx_voter_id` (`voter_id`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
        ";
        await cmd.ExecuteNonQueryAsync();
    }

    // ── 2. EXTEND EXISTING TABLES (add ClientCode columns) ───────────────────
    await AddColumnIfNotExists(conn, "membership_applications", "InstitutionName", "VARCHAR(200) NULL");
    await AddColumnIfNotExists(conn, "membership_applications", "ClientCode", "VARCHAR(20) NULL");
    await AddColumnIfNotExists(conn, "users", "ClientCode", "VARCHAR(20) NULL");
    await AddColumnIfNotExists(conn, "users", "IsActive", "TINYINT(1) DEFAULT 1");
    await AddColumnIfNotExists(conn, "users", "CreatedAt", "DATETIME NULL DEFAULT CURRENT_TIMESTAMP");
    await AddColumnIfNotExists(conn, "users", "UpdatedAt", "DATETIME NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP");
    await AddColumnIfNotExists(conn, "cibil_reports", "ClientCode", "VARCHAR(20) NULL");
    await AddColumnIfNotExists(conn, "verified_aadhars", "ClientCode", "VARCHAR(20) NULL");
    await AddColumnIfNotExists(conn, "verified_aadhars", "raw_response", "TEXT NULL");
    await AddColumnIfNotExists(conn, "reports", "ClientCode", "VARCHAR(20) NULL");

    // ── 2.2 FIX INDEXES (Custom) ────────────────────────────────────────────────
    using (var idxCmd = conn.CreateCommand())
    {
        // Unique index on AppId is now (AppId, ClientCode)
        idxCmd.CommandText = "SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'reports' AND INDEX_NAME = 'IX_reports_AppId';";
        if (Convert.ToInt32(await idxCmd.ExecuteScalarAsync()) > 0)
        {
            idxCmd.CommandText = "ALTER TABLE reports DROP INDEX IX_reports_AppId;";
            await idxCmd.ExecuteNonQueryAsync();
            Console.WriteLine("[MIGRATION] Dropped old global unique index IX_reports_AppId on 'reports' table.");
        }

        idxCmd.CommandText = "SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'reports' AND INDEX_NAME = 'IX_reports_AppId_ClientCode';";
        if (Convert.ToInt32(await idxCmd.ExecuteScalarAsync()) == 0)
        {
            idxCmd.CommandText = "ALTER TABLE reports ADD UNIQUE INDEX IX_reports_AppId_ClientCode (AppId, ClientCode);";
            await idxCmd.ExecuteNonQueryAsync();
            Console.WriteLine("[MIGRATION] Added new composite unique index IX_reports_AppId_ClientCode on 'reports' table.");
        }
    }
    await AddColumnIfNotExists(conn, "otp_verifications", "client_code", "VARCHAR(20) NULL");
    await AddColumnIfNotExists(conn, "verified_pans", "client_code", "VARCHAR(20) NULL");
    await AddColumnIfNotExists(conn, "verified_pans", "dob", "VARCHAR(20) NULL");
    await AddColumnIfNotExists(conn, "verified_pans", "pan_type", "VARCHAR(50) NULL");
    await AddColumnIfNotExists(conn, "clients", "logo_url", "VARCHAR(255) NULL");
    
    // ── 2.3 HOME LOAN SCHEMA UPDATES (Collateral & insurance) ──────────────────
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralHousingNaav", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralFlatNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralFloor", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralWing", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralPlotNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralNagarSector", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralRoadName", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralSuburb", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralDistrict", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralPinCode", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralHousingRegNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralHousingMemberNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralShareCertNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralSharesFrom", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralSharesTo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralArea", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralAreaType", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralBoundaryEast", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralBoundaryWest", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralBoundarySouth", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralBoundaryNorth", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralBuildingYear", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralSurveyNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralHissaNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralGatNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralMunicipalNo", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralOcReceived", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralOcDate", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralConveyanceDeed", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralConveyanceDeedDate", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralGovtValuation", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralMarketValuation", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CollateralRemarks", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "FixedAssetsJson", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_properties", "CurrentLoansJson", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_insurances", "InsuranceDetails", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_insurances", "OtherDetails", "LONGTEXT NULL");

    // ── 2.4 NEW SINGLE-TABLE: home_loan_applications ─────────────────────────
    using (var createCmd = conn.CreateCommand())
    {
        createCmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS `home_loan_applications` (
                `Id` INT NOT NULL AUTO_INCREMENT,
                `ClientCode` VARCHAR(255) NOT NULL DEFAULT '',
                `ApplicationDate` VARCHAR(500) NULL DEFAULT '',
                `Branch` VARCHAR(500) NULL DEFAULT '',
                `MemberNo` VARCHAR(500) NULL DEFAULT '',
                `LoanAccountNo` VARCHAR(500) NULL DEFAULT '',
                `ApplicantName` VARCHAR(500) NULL DEFAULT '',
                `ApplicantAge` VARCHAR(100) NULL DEFAULT '',
                `CoApplicantName` VARCHAR(500) NULL DEFAULT '',
                `CoApplicantAge` VARCHAR(100) NULL DEFAULT '',
                `LoanAmountNum` VARCHAR(255) NULL DEFAULT '',
                `LoanAmountWords` VARCHAR(1000) NULL DEFAULT '',
                `RepaymentMonths` VARCHAR(100) NULL DEFAULT '',
                `FirstInstalment` VARCHAR(255) NULL DEFAULT '',
                `InstalmentDate` VARCHAR(255) NULL DEFAULT '',
                `LoanPurpose` VARCHAR(1000) NULL DEFAULT '',
                `MaritalStatus` VARCHAR(100) NULL DEFAULT '',
                `DependentCount` VARCHAR(100) NULL DEFAULT '',
                `Guarantor1Name` VARCHAR(500) NULL DEFAULT '',
                `Guarantor1Age` VARCHAR(100) NULL DEFAULT '',
                `Guarantor2Name` VARCHAR(500) NULL DEFAULT '',
                `Guarantor2Age` VARCHAR(100) NULL DEFAULT '',
                `Guarantor3Name` VARCHAR(500) NULL DEFAULT '',
                `Guarantor3Age` VARCHAR(100) NULL DEFAULT '',
                `raw_json` LONGTEXT NULL,
                `CreatedAt` DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
                `UpdatedAt` DATETIME(6) NULL,
                PRIMARY KEY (`Id`),
                INDEX `IX_home_loan_applications_ClientCode` (`ClientCode`),
                INDEX `IX_home_loan_applications_ApplicantName` (`ApplicantName`),
                INDEX `IX_home_loan_applications_CreatedAt` (`CreatedAt`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";
        await createCmd.ExecuteNonQueryAsync();
        Console.WriteLine("[MIGRATION] Ensured home_loan_applications table exists.");
    }
    // Ensure columns exist (in case table was created by EF without them)
    await AddColumnIfNotExists(conn, "home_loan_applications", "raw_json", "LONGTEXT NULL");
    await AddColumnIfNotExists(conn, "home_loan_applications", "UpdatedAt", "DATETIME(6) NULL");

    // ── 2.1 ADD INDEXES (Performance) ───────────────────────────────────────────
    await AddIndexIfNotExists(conn, "cibil_reports", "idx_cibil_created_at", "CreatedAt");
    await AddIndexIfNotExists(conn, "cibil_reports", "idx_cibil_client_created", "ClientCode, CreatedAt");

    // ── 3. SEED RBAC DATA (idempotent) ───────────────────────────────────────
    using (var seedCmd = conn.CreateCommand())
    {
        seedCmd.CommandText = @"
            INSERT IGNORE INTO `roles` (`role_name`, `description`) VALUES 
                ('SUPER_ADMIN', 'System owner — full access'),
                ('ADMIN', 'Legacy admin role'),
                ('CLIENT', 'Bank/Society user — view-only access'),
                ('BANK_ADMIN', 'Admin (Bank Manager) - Manages bank users and monitors activities'),
                ('OPERATOR', 'Operator (Data Entry) - Performs KYC verifications'),
                ('AUDITOR', 'Auditor - Reviews reports, transactions, and compliance'),
                ('VIEWER', 'Viewer - Read-only access for management');

            INSERT IGNORE INTO `permissions` (`permission_name`, `description`) VALUES 
                ('ADD_CREDIT', 'Can add credit to wallets'),
                ('VIEW_BALANCE', 'Can view credit balance'),
                ('VIEW_TRANSACTIONS', 'Can view credit transactions'),
                ('MANAGE_USERS', 'Can manage users'),
                ('VIEW_REPORTS', 'Can view reports'),
                ('MANAGE_RATES', 'Can set service rates'),
                ('MANAGE_CLIENTS', 'Can manage client registrations'),
                ('DASHBOARD_VIEW', 'Access to dashboard'),
                ('AADHAAR_VERIFY', 'Perform Aadhaar verification'),
                ('PAN_VERIFY', 'Perform PAN verification'),
                ('CIBIL_CHECK', 'Perform CIBIL check'),
                ('MOBILE_VERIFY', 'Perform Mobile verification'),
                ('DL_VERIFY', 'Perform DL verification'),
                ('PASSPORT_VERIFY', 'Perform Passport verification'),
                ('VOTER_VERIFY', 'Perform Voter ID verification'),
                ('GST_VERIFY', 'Perform GST verification'),
                ('UDYAM_VERIFY', 'Perform Udyam verification'),
                ('VIEW_HISTORY', 'View verification history'),
                ('DOWNLOAD_REPORTS', 'Download reports'),
                ('VIEW_AUDIT_LOGS', 'View audit logs');

            -- SUPER_ADMIN gets ALL permissions
            INSERT IGNORE INTO `role_permissions` (`role_id`, `permission_id`)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE r.role_name = 'SUPER_ADMIN'
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id
                );

            -- ADMIN gets ALL permissions (backward compat)
            INSERT IGNORE INTO `role_permissions` (`role_id`, `permission_id`)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE r.role_name = 'ADMIN'
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id
                );

            -- CLIENT gets view-only permissions
            INSERT IGNORE INTO `role_permissions` (`role_id`, `permission_id`)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE r.role_name = 'CLIENT' AND p.permission_name IN ('VIEW_BALANCE', 'VIEW_TRANSACTIONS', 'VIEW_REPORTS', 'DASHBOARD_VIEW', 'VIEW_HISTORY')
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id
                );

            -- BANK_ADMIN: Full Operational Control + User Management
            INSERT IGNORE INTO `role_permissions` (`role_id`, `permission_id`)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE r.role_name = 'BANK_ADMIN' 
                AND p.permission_name IN (
                    'DASHBOARD_VIEW', 'AADHAAR_VERIFY', 'PAN_VERIFY', 'CIBIL_CHECK', 'MOBILE_VERIFY', 
                    'DL_VERIFY', 'PASSPORT_VERIFY', 'VOTER_VERIFY', 'GST_VERIFY', 'UDYAM_VERIFY', 
                    'VIEW_HISTORY', 'DOWNLOAD_REPORTS', 'VIEW_BALANCE', 'VIEW_TRANSACTIONS', 
                    'MANAGE_USERS', 'VIEW_AUDIT_LOGS'
                )
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id
                );

            -- OPERATOR: All Operations, No User Management
            INSERT IGNORE INTO `role_permissions` (`role_id`, `permission_id`)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE r.role_name = 'OPERATOR' 
                AND p.permission_name IN (
                    'DASHBOARD_VIEW', 'AADHAAR_VERIFY', 'PAN_VERIFY', 'CIBIL_CHECK', 'MOBILE_VERIFY', 
                    'DL_VERIFY', 'PASSPORT_VERIFY', 'VOTER_VERIFY', 'GST_VERIFY', 'UDYAM_VERIFY', 
                    'VIEW_HISTORY', 'DOWNLOAD_REPORTS', 'VIEW_BALANCE', 'VIEW_TRANSACTIONS', 'VIEW_AUDIT_LOGS'
                )
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id
                );

            -- AUDITOR: Viewers + Audit Logs, No Verifications
            INSERT IGNORE INTO `role_permissions` (`role_id`, `permission_id`)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE r.role_name = 'AUDITOR' 
                AND p.permission_name IN (
                    'DASHBOARD_VIEW', 'VIEW_HISTORY', 'DOWNLOAD_REPORTS', 'VIEW_BALANCE', 'VIEW_TRANSACTIONS', 'VIEW_AUDIT_LOGS'
                )
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id
                );

            -- VIEWER: Basic View only
            INSERT IGNORE INTO `role_permissions` (`role_id`, `permission_id`)
                SELECT r.id, p.id FROM roles r CROSS JOIN permissions p
                WHERE r.role_name = 'VIEWER' 
                AND p.permission_name IN (
                    'DASHBOARD_VIEW', 'VIEW_HISTORY', 'DOWNLOAD_REPORTS', 'VIEW_BALANCE', 'VIEW_TRANSACTIONS'
                )
                AND NOT EXISTS (
                    SELECT 1 FROM role_permissions rp WHERE rp.role_id = r.id AND rp.permission_id = p.id
                );

        ";
        await seedCmd.ExecuteNonQueryAsync();
    }

    // ── 4. SEED DEFAULT SUPER_ADMIN USER (idempotent) ────────────────────────
    using (var saCheck = conn.CreateCommand())
    {
        saCheck.CommandText = "SELECT COUNT(*) FROM users WHERE UserLoginId = 'superadmin';";
        var saCount = Convert.ToInt32(await saCheck.ExecuteScalarAsync());
        if (saCount == 0)
        {
            var hashedPw = BCrypt.Net.BCrypt.HashPassword("Admin@123");
            using var saInsert = conn.CreateCommand();
            saInsert.CommandText = $@"
                INSERT INTO users (UserName, UserLoginId, UserPwd, ClientCode, IsActive, CreatedAt, UpdatedAt)
                VALUES ('Super Admin', 'superadmin', '{hashedPw}', NULL, 1, NOW(), NOW());
            ";
            await saInsert.ExecuteNonQueryAsync();

            // Assign SUPER_ADMIN role (idempotent)
            using var saRole = conn.CreateCommand();
            saRole.CommandText = @"
                INSERT IGNORE INTO user_roles (user_id, role_id)
                SELECT u.UserCode, r.id FROM users u, roles r
                WHERE u.UserLoginId = 'superadmin' AND r.role_name = 'SUPER_ADMIN'
                AND NOT EXISTS (
                    SELECT 1 FROM user_roles ur 
                    WHERE ur.user_id = u.UserCode AND ur.role_id = r.id
                );
            ";
            await saRole.ExecuteNonQueryAsync();
        }
        else
        {
            // Even if user exists, ensure they have the role
            using var saRoleFix = conn.CreateCommand();
            saRoleFix.CommandText = @"
                INSERT IGNORE INTO user_roles (user_id, role_id)
                SELECT u.UserCode, r.id FROM users u, roles r
                WHERE u.UserLoginId = 'superadmin' AND r.role_name = 'SUPER_ADMIN'
                AND NOT EXISTS (
                    SELECT 1 FROM user_roles ur 
                    WHERE ur.user_id = u.UserCode AND ur.role_id = r.id
                );";
            int rows = await saRoleFix.ExecuteNonQueryAsync();
            if (rows > 0) Console.WriteLine("[SEED] Assigned missing SUPER_ADMIN role to existing superadmin user.");
            else Console.WriteLine("[SEED] Superadmin user already has correct role.");
        }
    }

    await conn.CloseAsync();
}

app.Run();


// ── Migration Helpers ────────────────────────────────────────────────────────
async Task AddColumnIfNotExists(System.Data.Common.DbConnection conn, string table, string column, string definition)
{
    using var checkCmd = conn.CreateCommand();
    checkCmd.CommandText = $@"
        SELECT COUNT(*) FROM information_schema.COLUMNS 
        WHERE TABLE_SCHEMA = DATABASE() 
          AND TABLE_NAME = '{table}' 
          AND COLUMN_NAME = '{column}';";
    var count = Convert.ToInt32(await checkCmd.ExecuteScalarAsync());
    if (count == 0)
    {
        using var alterCmd = conn.CreateCommand();
        alterCmd.CommandText = $"ALTER TABLE `{table}` ADD COLUMN `{column}` {definition};";
        await alterCmd.ExecuteNonQueryAsync();
    }
}

async Task AddIndexIfNotExists(System.Data.Common.DbConnection conn, string table, string indexName, string columns)
{
    using var checkCmd = conn.CreateCommand();
    checkCmd.CommandText = $@"
        SELECT COUNT(*) FROM information_schema.STATISTICS 
        WHERE TABLE_SCHEMA = DATABASE() 
          AND TABLE_NAME = '{table}' 
          AND INDEX_NAME = '{indexName}';";
    var count = Convert.ToInt32(await checkCmd.ExecuteScalarAsync());
    if (count == 0)
    {
        using var alterCmd = conn.CreateCommand();
        alterCmd.CommandText = $"ALTER TABLE `{table}` ADD INDEX `{indexName}` ({columns});";
        await alterCmd.ExecuteNonQueryAsync();
    }
}
