using Campusza.Utils;

namespace Campusza.Services.Campusza
{
    /// <summary>
    /// Settings screens and writes belong to the organisation owner (<c>admin</c>).
    /// <c>admin_staff</c> keeps the rest of the admin app.
    /// </summary>
    public static class SettingsAccess
    {
        public const string OwnerAdminOnly = "Only the school administrator can change settings.";

        public static async Task RequireOwnerAdminAsync(IDb db, string orgId, string? email)
        {
            var caller = await FeeAccess.RequireUserAsync(db, orgId, email);
            if (!string.Equals(caller.role, "admin", StringComparison.OrdinalIgnoreCase))
                throw new AppException(AppException.ErrorCodes.BadRequest, OwnerAdminOnly);
        }

        public static async Task RequireOwnerAdminAsync(IDbProvider dbprovider, string orgId, string? email)
        {
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            await RequireOwnerAdminAsync(db, orgId, email);
        }
    }
}
