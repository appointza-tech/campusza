using Campusza.Services.Campusza;
using Campusza.Utils;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Campusza.Tests;

public class CampuszaAuthHttpTests
{
    private sealed class UnusedDbProvider : IDbProvider
    {
        public Task<IDb> GetDb(string? connectionString = null) =>
            throw new InvalidOperationException("Auth rejection must happen before any database call.");
    }

    private static async Task<int> InvokeAsync(Action<HttpContext> configure)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/campusza/page/GetAdminDashboardPage";
        context.Request.Method = "POST";
        configure(context);
        var middleware = new CampuszaAuthMiddleware(_ => Task.CompletedTask, new UnusedDbProvider());
        await middleware.Invoke(context);
        return context.Response.StatusCode;
    }

    [Fact]
    public async Task Missing_token_returns_401()
    {
        var status = await InvokeAsync(_ => { });
        Assert.Equal(StatusCodes.Status401Unauthorized, status);
    }

    [Fact]
    public async Task Invalid_token_returns_401()
    {
        var status = await InvokeAsync(context =>
        {
            context.Request.Headers.Authorization = "Bearer invalid.token.value";
            context.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
        });
        Assert.Equal(StatusCodes.Status401Unauthorized, status);
    }

    [Fact]
    public async Task Public_login_skips_auth_gate()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/User/Login";
        var called = false;
        var middleware = new CampuszaAuthMiddleware(_ =>
        {
            called = true;
            return Task.CompletedTask;
        }, new UnusedDbProvider());
        await middleware.Invoke(context);
        Assert.True(called);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }
}
