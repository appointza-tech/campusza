using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Campusza.Models.Campusza;
using Campusza.Utils;
using Microsoft.IdentityModel.Tokens;

namespace Campusza.Services.Campusza
{
    public sealed class CampuszaCaller
    {
        public string userId { get; set; } = "";
        public string email { get; set; } = "";
        public string role { get; set; } = "";
        public string organizationId { get; set; } = "";
        public string profileId { get; set; } = "";
        public bool isFactory { get; set; }
    }

    public static class CampuszaAuth
    {
        public const string CallerItemKey = "campusza_caller";
        public const string DevSecret = "campusza-local-dev-jwt-secret-change-me-32b";

        public static string ResolveSecret(IConfiguration configuration, IHostEnvironment environment)
        {
            var secret = FirstNonEmpty(
                Environment.GetEnvironmentVariable("JWT_SECRET"),
                configuration["Jwt:Secret"],
                configuration["ApplicationSettings:jwtsecret"]);

            if (string.IsNullOrWhiteSpace(secret))
            {
                if (environment.IsProduction())
                    throw new InvalidOperationException("JWT_SECRET or Jwt:Secret must be set in production.");
                return DevSecret;
            }

            secret = secret.Trim();
            if (secret.Length < 32)
                throw new InvalidOperationException("JWT signing secret must be at least 32 characters.");
            if (environment.IsProduction() && string.Equals(secret, DevSecret, StringComparison.Ordinal))
                throw new InvalidOperationException("Replace the local development JWT secret before production.");
            return secret;
        }

        public static SymmetricSecurityKey SigningKey(string secret) =>
            new(Encoding.UTF8.GetBytes(secret));

        public static string IssueToken(string secret, UserLoginRes user, TimeSpan? lifetime = null)
        {
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, user.userId ?? ""),
                new("user_id", user.userId ?? ""),
                new(ClaimTypes.NameIdentifier, user.userId ?? ""),
                new(ClaimTypes.Email, user.email ?? ""),
                new(ClaimTypes.Role, (user.role ?? "").Trim().ToLowerInvariant()),
                new("organization_id", user.organizationId ?? ""),
                new("profile_id", FirstNonEmpty(user.studentId, user.staffId) ?? ""),
                new("isfactory", user.isfactory ? "true" : "false"),
            };
            var creds = new SigningCredentials(SigningKey(secret), SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(
                issuer: "campusza",
                audience: "campusza",
                claims: claims,
                notBefore: DateTime.UtcNow.AddMinutes(-1),
                expires: DateTime.UtcNow.Add(lifetime ?? TimeSpan.FromHours(12)),
                signingCredentials: creds);
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public static TokenValidationParameters ValidationParameters(string secret) => new()
        {
            ValidateIssuer = true,
            ValidIssuer = "campusza",
            ValidateAudience = true,
            ValidAudience = "campusza",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = SigningKey(secret),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.NameIdentifier,
        };

        public static CampuszaCaller? ReadCaller(HttpContext? context)
        {
            if (context?.Items[CallerItemKey] is CampuszaCaller caller)
                return caller;
            return null;
        }


        public static bool IsPublicPath(PathString path)
        {
            var p = (path.Value ?? "").TrimEnd('/').ToLowerInvariant();
            if (p is "/health" or "/api/campusza/version")
                return true;
            if (p.StartsWith("/api/user/login", StringComparison.Ordinal) ||
                p.StartsWith("/api/user/checkmobile", StringComparison.Ordinal) ||
                p.StartsWith("/api/user/loginwithmobile", StringComparison.Ordinal))
                return true;
            if (p.StartsWith("/api/campusza/authentication/", StringComparison.Ordinal))
                return true;
            if (p == "/api/campusza/organization/register")
                return true;
            return false;
        }

        /// <summary>Returns false when the signed-in role may not call this path.</summary>
        public static bool RoleAllows(string path, CampuszaCaller caller)
        {
            var p = (path ?? "").TrimEnd('/').ToLowerInvariant();
            var role = (caller.role ?? "").Trim().ToLowerInvariant();
            var admin = role is "admin" or "admin_staff";
            var staffOrAdmin = admin || role == "staff";
            var family = role is "student" or "parent";

            if (p.Contains("/getplatformdashboardpage") || p.Contains("/saveplatformstudentpricing") || p.Contains("/adminplatform"))
                return caller.isFactory;

            if (IsOwnerSettingsPath(p))
                return role == "admin";

            if (p.Contains("/getparent") || p.Contains("/campusza/parent/"))
                return family || admin;

            if (p.Contains("/getstudent") || p.Contains("/studentportal"))
                return role == "student" || admin;

            if (p.Contains("/feebilling/receipt"))
                return admin || family;

            if (IsAdminOnlyPath(p))
                return admin || (caller.isFactory && p.Contains("/platform"));

            if (IsStaffPath(p))
                return staffOrAdmin;

            return true;
        }

        public static bool ClientOrganizationConflicts(string? clientOrganizationId, CampuszaCaller caller)
        {
            var client = (clientOrganizationId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(client))
                return false;
            if (caller.isFactory && string.IsNullOrWhiteSpace(caller.organizationId))
                return false;
            return !string.Equals(client, caller.organizationId?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsOwnerSettingsPath(string p) =>
            p.Contains("/getadminsettingspage") ||
            p.Contains("/saveorganizationbranding") ||
            p.Contains("/saveadmissionnumbersettings") ||
            p.Contains("/saveexamhalfdaylatestend");

        private static bool IsAdminOnlyPath(string p)
        {
            if (p.Contains("/getstaff") || p.Contains("/getstudent") || p.Contains("/getparent"))
                return false;

            return p.Contains("/getadmin") ||
                   p.Contains("/examseries/") ||
                   p.Contains("/exammarks/approveregister") ||
                   p.Contains("/exammarks/reopenregister") ||
                   p.Contains("/exammarks/publishresults") ||
                   p.Contains("/exammarks/listpendingapprovals") ||
                   p.Contains("/studentfee/") ||
                   p.Contains("/feebilling/") ||
                   p.Contains("/studentpromotion/") ||
                   p.Contains("/rosterimport/") ||
                   p.Contains("/yearexport/") ||
                   p.Contains("/staffreplacement/") ||
                   p.Contains("/college/save") ||
                   p.Contains("/college/delete") ||
                   p.Contains("/college/promote");
        }

        private static bool IsStaffPath(string p) =>
            p.Contains("/getstaff") ||
            p.Contains("/homework/getstaff") ||
            p.Contains("/homework/save") ||
            p.Contains("/homework/delete") ||
            p.Contains("/attendance/getstaff") ||
            p.Contains("/attendance/savebulk") ||
            p.Contains("/exammarks/getregister") ||
            p.Contains("/exammarks/saveregister") ||
            p.Contains("/exammarks/submitregister") ||
            p.Contains("/staffleave/selectmine");

        private static string? FirstNonEmpty(params string?[] values)
        {
            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }
            return null;
        }
    }

    public sealed class CampuszaAuthMiddleware
    {
        private readonly RequestDelegate next;
        private readonly IDbProvider dbprovider;
        private readonly CampuszaCache? cache;

        public CampuszaAuthMiddleware(RequestDelegate next, IDbProvider dbprovider, CampuszaCache? cache = null)
        {
            this.next = next;
            this.dbprovider = dbprovider;
            this.cache = cache;
        }

        public async Task Invoke(HttpContext context)
        {
            var path = context.Request.Path;
            if (!path.StartsWithSegments("/api") || CampuszaAuth.IsPublicPath(path))
            {
                await next(context);
                return;
            }

            if (context.User?.Identity?.IsAuthenticated != true)
            {
                await Write(context, StatusCodes.Status401Unauthorized, "Sign in required.");
                return;
            }

            var userId = context.User.FindFirstValue("user_id")
                ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                ?? "";
            if (string.IsNullOrWhiteSpace(userId))
            {
                await Write(context, StatusCodes.Status401Unauthorized, "Sign in required.");
                return;
            }

            var caller = await LoadCallerAsync(userId);
            if (caller == null)
            {
                await Write(context, StatusCodes.Status401Unauthorized, "Sign in required.");
                return;
            }

            context.Items[CampuszaAuth.CallerItemKey] = caller;
            var requestState = context.RequestServices.GetService<RequestState>();
            requestState?.SetUserContext(new global::Campusza.Models.UsersContext
            {
                userid = long.TryParse(caller.userId, out var numericId) ? numericId : 1,
                useremail = caller.email,
                organisationid = long.TryParse(caller.organizationId, out var numericOrg) ? numericOrg : 0,
                username = caller.email,
            });

            if (!CampuszaAuth.RoleAllows(path.Value ?? "", caller))
            {
                await Write(context, StatusCodes.Status403Forbidden, "You are not allowed to do this.");
                return;
            }

            var clientOrg = await ReadClientOrganizationAsync(context);
            if (CampuszaAuth.ClientOrganizationConflicts(clientOrg, caller) &&
                !CampuszaAuth.IsPublicPath(path) &&
                !(caller.isFactory && (path.Value ?? "").Contains("Platform", StringComparison.OrdinalIgnoreCase)))
            {
                await Write(context, StatusCodes.Status403Forbidden, "Organization does not match the signed-in account.");
                return;
            }

            await StampVerifiedIdentityAsync(context, caller);
            await next(context);
        }

        private async Task<CampuszaCaller?> LoadCallerAsync(string userId)
        {
            if (cache != null && cache.TryGetAuthUser(userId, out var cached) && cached != null)
                return cached;

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                SELECT id, email, role, organization_id, profile_id, COALESCE(isfactory, false) AS isfactory
                FROM users
                WHERE id = @id AND is_active = true AND lower(status) = 'active'
                LIMIT 1");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = userId.Trim();
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return null;
            var caller = new CampuszaCaller
            {
                userId = reader["id"]?.ToString()?.Trim() ?? "",
                email = reader["email"]?.ToString()?.Trim() ?? "",
                role = reader["role"]?.ToString()?.Trim() ?? "",
                organizationId = reader["organization_id"]?.ToString()?.Trim() ?? "",
                profileId = reader["profile_id"]?.ToString()?.Trim() ?? "",
                isFactory = reader["isfactory"] != DBNull.Value && Convert.ToBoolean(reader["isfactory"]),
            };
            cache?.SetAuthUser(caller);
            return caller;
        }

        private static async Task<string> ReadClientOrganizationAsync(HttpContext context)
        {
            var queryOrg = context.Request.Query["organizationid"].FirstOrDefault()
                ?? context.Request.Query["organizationId"].FirstOrDefault()
                ?? "";
            if (!string.IsNullOrWhiteSpace(queryOrg))
                return queryOrg.Trim();

            if (context.Request.HasFormContentType)
            {
                var form = await context.Request.ReadFormAsync();
                return (form["organizationid"].FirstOrDefault() ?? form["organizationId"].FirstOrDefault() ?? "").Trim();
            }

            if (context.Request.ContentLength is > 0 &&
                (context.Request.ContentType ?? "").Contains("json", StringComparison.OrdinalIgnoreCase))
            {
                context.Request.EnableBuffering();
                using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                var body = await reader.ReadToEndAsync();
                context.Request.Body.Position = 0;
                if (string.IsNullOrWhiteSpace(body))
                    return "";
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(body);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("item", out var item) && item.ValueKind == System.Text.Json.JsonValueKind.Object)
                        root = item;
                    foreach (var name in new[] { "organizationid", "organizationId", "organization_id" })
                    {
                        if (root.TryGetProperty(name, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String)
                            return value.GetString()?.Trim() ?? "";
                    }
                }
                catch
                {
                    return "";
                }
            }

            return "";
        }

        private static async Task StampVerifiedIdentityAsync(HttpContext context, CampuszaCaller caller)
        {
            if (context.Request.ContentLength is not > 0)
                return;
            if (!(context.Request.ContentType ?? "").Contains("json", StringComparison.OrdinalIgnoreCase))
                return;

            context.Request.EnableBuffering();
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
            context.Request.Body.Position = 0;
            if (string.IsNullOrWhiteSpace(body))
                return;

            try
            {
                var node = System.Text.Json.Nodes.JsonNode.Parse(body);
                if (node is not System.Text.Json.Nodes.JsonObject root)
                    return;
                var target = root["item"] as System.Text.Json.Nodes.JsonObject ?? root;
                Stamp(target, "email", caller.email);
                Stamp(target, "actoremail", caller.email);
                Stamp(target, "useremail", caller.email);
                Stamp(target, "organizationid", caller.organizationId);
                Stamp(target, "organizationId", caller.organizationId);
                var bytes = Encoding.UTF8.GetBytes(root.ToJsonString());
                context.Request.Body = new MemoryStream(bytes);
                context.Request.ContentLength = bytes.Length;
            }
            catch
            {
                context.Request.Body.Position = 0;
            }
        }

        private static void Stamp(System.Text.Json.Nodes.JsonObject target, string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            target[key] = value;
        }

        private static async Task Write(HttpContext context, int status, string message)
        {
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(new { message }));
        }
    }
}
