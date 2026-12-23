using System.Data.Common;
using System.Globalization;
using Campusza.Models;
using Campusza.Utils;

namespace Campusza.Services.Campusza
{
    public class OrganizationIdResolver
    {
        private readonly IDbProvider dbprovider;
        private readonly RequestState requeststate;
        private readonly IHttpContextAccessor httpContextAccessor;

        public OrganizationIdResolver(IDbProvider dbprovider, RequestState requeststate, IHttpContextAccessor? httpContextAccessor = null)
        {
            this.dbprovider = dbprovider;
            this.requeststate = requeststate;
            this.httpContextAccessor = httpContextAccessor ?? new HttpContextAccessor();
        }

        private CampuszaCaller? CurrentCaller() => CampuszaAuth.ReadCaller(httpContextAccessor.HttpContext);

        public async Task<string> RequireAsync(string organizationId, string email = "")
        {
            var caller = CurrentCaller();
            if (caller != null)
            {
                if (CampuszaAuth.ClientOrganizationConflicts(organizationId, caller) && !caller.isFactory)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Organization does not match the signed-in account.");
                if (!string.IsNullOrWhiteSpace(caller.organizationId))
                    return caller.organizationId;
            }

            var resolved = await ResolveAsync(organizationId, email);
            if (string.IsNullOrWhiteSpace(resolved))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Organization ID is required.");
            return resolved;
        }

        /// <summary>
        /// Resolves organization from authenticated session or verified user email only.
        /// Never authorizes using a client-supplied organization id alone.
        /// </summary>
        public async Task<string> RequireTrustedAsync(string organizationId, string email = "")
        {
            var caller = CurrentCaller();
            if (caller != null && !string.IsNullOrWhiteSpace(caller.organizationId))
            {
                if (CampuszaAuth.ClientOrganizationConflicts(organizationId, caller) && !caller.isFactory)
                    throw new AppException(AppException.ErrorCodes.BadRequest, "Organization does not match the signed-in account.");
                return caller.organizationId;
            }

            var trimmedEmail = email?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(trimmedEmail))
            {
                var sessionEmail = requeststate.usercontext?.useremail?.Trim() ?? "";
                trimmedEmail = sessionEmail;
            }

            var ctxOrg = requeststate.usercontext?.organisationid > 0
                ? requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture)
                : "";

            if (!string.IsNullOrWhiteSpace(ctxOrg))
            {
                var trimmedClientOrg = organizationId?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(trimmedClientOrg))
                    ExamTenantGuard.EnsureClientOrganizationBinding(trimmedClientOrg, ctxOrg);
                return ctxOrg;
            }

            if (!string.IsNullOrWhiteSpace(trimmedEmail))
            {
                var fromEmail = await LookupOrganizationIdByEmail(trimmedEmail);
                if (string.IsNullOrWhiteSpace(fromEmail))
                {
                    throw new AppException(AppException.ErrorCodes.BadRequest,
                        "Organization could not be resolved for this user.");
                }

                var trimmedClientOrg = organizationId?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(trimmedClientOrg))
                    ExamTenantGuard.EnsureClientOrganizationBinding(trimmedClientOrg, fromEmail);
                return fromEmail;
            }

            var clientOnlyOrg = organizationId?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(clientOnlyOrg) && await OrganizationExistsAsync(clientOnlyOrg))
                return clientOnlyOrg;

            throw new AppException(AppException.ErrorCodes.BadRequest,
                "Organization could not be resolved from authenticated session.");
        }

        public async Task<string> ResolveAsync(string organizationId, string email = "")
        {
            var trimmedClientOrg = organizationId?.Trim() ?? "";
            var trimmedEmail = email?.Trim() ?? "";

            if (!string.IsNullOrWhiteSpace(trimmedEmail) && !string.IsNullOrWhiteSpace(trimmedClientOrg))
            {
                var orgFromEmail = await LookupOrganizationIdByEmail(trimmedEmail);
                ExamTenantGuard.EnsureClientOrganizationBinding(trimmedClientOrg, orgFromEmail);
            }

            var ctxOrg = requeststate.usercontext?.organisationid > 0
                ? requeststate.usercontext.organisationid.ToString(CultureInfo.InvariantCulture)
                : "";

            if (!string.IsNullOrWhiteSpace(ctxOrg))
            {
                if (!string.IsNullOrWhiteSpace(trimmedClientOrg)
                    && !OrganizationIdsEquivalent(trimmedClientOrg, ctxOrg))
                {
                    throw new AppException(AppException.ErrorCodes.BadRequest,
                        "Organization does not match authenticated session.");
                }
                return ctxOrg;
            }

            if (!string.IsNullOrWhiteSpace(trimmedClientOrg))
                return trimmedClientOrg;

            if (!string.IsNullOrWhiteSpace(trimmedEmail))
            {
                var fromEmail = await LookupOrganizationIdByEmail(trimmedEmail);
                if (!string.IsNullOrWhiteSpace(fromEmail))
                    return fromEmail;
            }

            return "";
        }

        private static bool OrganizationIdsEquivalent(string a, string b) =>
            string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

        private async Task<bool> OrganizationExistsAsync(string organizationId)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            const string query = @"
                SELECT 1 FROM organizations
                WHERE trim(id::text) = trim(@organization_id)
                LIMIT 1";

            var command = db.GetCommand(query);
            db.AddParameter(command, "organization_id", DbTypes.Types.String).Value = organizationId.Trim();

            using DbDataReader reader = await db.Execute(command);
            return await reader.ReadAsync();
        }

        private async Task<string> LookupOrganizationIdByEmail(string email)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            const string query = @"
                SELECT organization_id
                FROM users
                WHERE LOWER(TRIM(email)) = LOWER(TRIM(@email))
                  AND is_active = true
                LIMIT 1";

            var command = db.GetCommand(query);
            db.AddParameter(command, "email", DbTypes.Types.String).Value = email;

            using DbDataReader reader = await db.Execute(command);
            if (!await reader.ReadAsync())
                return "";

            return reader["organization_id"]?.ToString()?.Trim() ?? "";
        }
    }
}
