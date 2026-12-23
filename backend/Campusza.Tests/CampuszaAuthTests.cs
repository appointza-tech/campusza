using System.IdentityModel.Tokens.Jwt;
using Campusza.Models.Campusza;
using Campusza.Services.Campusza;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Campusza.Tests;

public class CampuszaAuthTests
{
    private const string Secret = "campusza-unit-test-jwt-secret-value-32";

    private static UserLoginRes SampleUser(string role, string org = "org-a") => new()
    {
        userId = "user-1",
        email = "admin@school.test",
        role = role,
        organizationId = org,
        isfactory = false,
    };

    [Fact]
    public void Issued_token_round_trips_user_org_and_role()
    {
        var token = CampuszaAuth.IssueToken(Secret, SampleUser("admin"));
        var handler = new JwtSecurityTokenHandler();
        var principal = handler.ValidateToken(token, CampuszaAuth.ValidationParameters(Secret), out _);
        Assert.Equal("user-1", principal.FindFirst("user_id")?.Value);
        Assert.Equal("org-a", principal.FindFirst("organization_id")?.Value);
        Assert.Equal("admin", principal.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value);
    }

    [Fact]
    public void Invalid_token_fails_validation()
    {
        var handler = new JwtSecurityTokenHandler();
        Assert.ThrowsAny<Exception>(() =>
            handler.ValidateToken("not-a-token", CampuszaAuth.ValidationParameters(Secret), out _));
    }

    [Fact]
    public void Missing_public_login_paths_stay_anonymous()
    {
        Assert.True(CampuszaAuth.IsPublicPath("/api/User/Login"));
        Assert.True(CampuszaAuth.IsPublicPath("/api/User/LoginWithMobile"));
        Assert.True(CampuszaAuth.IsPublicPath("/api/campusza/Authentication/ForgotPassword"));
        Assert.True(CampuszaAuth.IsPublicPath("/api/campusza/Organization/Register"));
        Assert.False(CampuszaAuth.IsPublicPath("/api/campusza/page/GetAdminDashboardPage"));
    }

    [Fact]
    public void Staff_cannot_open_admin_dashboard_or_settings()
    {
        var staff = new CampuszaCaller { role = "staff", organizationId = "org-a", userId = "u1" };
        Assert.False(CampuszaAuth.RoleAllows("/api/campusza/page/GetAdminDashboardPage", staff));
        Assert.False(CampuszaAuth.RoleAllows("/api/campusza/page/SaveOrganizationBranding", staff));
        Assert.True(CampuszaAuth.RoleAllows("/api/campusza/page/GetStaffDashboardPage", staff));
    }

    [Fact]
    public void Admin_staff_cannot_write_owner_settings()
    {
        var office = new CampuszaCaller { role = "admin_staff", organizationId = "org-a", userId = "u2" };
        Assert.False(CampuszaAuth.RoleAllows("/api/campusza/page/SaveOrganizationBranding", office));
        Assert.True(CampuszaAuth.RoleAllows("/api/campusza/page/GetAdminDashboardPage", office));
    }

    [Fact]
    public void Platform_pages_require_factory_user()
    {
        var admin = new CampuszaCaller { role = "admin", organizationId = "org-a", userId = "u3" };
        var factory = new CampuszaCaller { role = "admin", organizationId = "org-a", userId = "u4", isFactory = true };
        Assert.False(CampuszaAuth.RoleAllows("/api/campusza/page/GetPlatformDashboardPage", admin));
        Assert.True(CampuszaAuth.RoleAllows("/api/campusza/page/GetPlatformDashboardPage", factory));
    }

    [Fact]
    public void Cross_org_client_id_is_rejected()
    {
        var caller = new CampuszaCaller { role = "admin", organizationId = "org-a", userId = "u5" };
        Assert.True(CampuszaAuth.ClientOrganizationConflicts("org-b", caller));
        Assert.False(CampuszaAuth.ClientOrganizationConflicts("org-a", caller));
        Assert.False(CampuszaAuth.ClientOrganizationConflicts("", caller));
    }
}
