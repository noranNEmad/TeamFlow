using Microsoft.AspNetCore.Http;
using TeamFlow.Application.Common.Interfaces;
using TeamFlow.Infrastructure.Persistence.Interceptors;
using Xunit;

namespace TeamFlow.UnitTests.Infrastructure;

public class TenantRlsConnectionInterceptorTests
{
    private sealed class StubCurrentUserService : ICurrentUserService
    {
        public Guid? UserId { get; set; }
        public Guid? OrganizationId { get; set; }
        public string? Email { get; set; }
        public string? Role { get; set; }
        public bool IsAuthenticated { get; set; }
    }

    private sealed class StubHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }

    [Fact]
    public void ResolveSessionContext_ForAuthenticatedTenantRequest_SetsTenantAndUserWithBypassOff()
    {
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/projects";

        var interceptor = new TenantRlsConnectionInterceptor(
            new StubCurrentUserService { OrganizationId = tenantId, UserId = userId, IsAuthenticated = true },
            new StubHttpContextAccessor { HttpContext = httpContext });

        var (resolvedTenant, resolvedUser, bypassRls) = interceptor.ResolveSessionContext();

        Assert.Equal(tenantId.ToString(), resolvedTenant);
        Assert.Equal(userId.ToString(), resolvedUser);
        Assert.Equal("off", bypassRls);
    }

    [Theory]
    [InlineData("/api/auth/login")]
    [InlineData("/api/auth/register")]
    [InlineData("/api/auth/refresh-token")]
    public void ResolveSessionContext_ForAnonymousAuthEndpoints_EnablesBypass(string authPath)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = authPath;

        var interceptor = new TenantRlsConnectionInterceptor(
            new StubCurrentUserService { IsAuthenticated = false },
            new StubHttpContextAccessor { HttpContext = httpContext });

        var (resolvedTenant, resolvedUser, bypassRls) = interceptor.ResolveSessionContext();

        Assert.Equal(string.Empty, resolvedTenant);
        Assert.Equal(string.Empty, resolvedUser);
        Assert.Equal("on", bypassRls);
    }

    [Fact]
    public void ResolveSessionContext_ForUnauthenticatedNonAuthEndpoint_FailsClosed()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/projects";

        var interceptor = new TenantRlsConnectionInterceptor(
            new StubCurrentUserService { IsAuthenticated = false },
            new StubHttpContextAccessor { HttpContext = httpContext });

        var (resolvedTenant, resolvedUser, bypassRls) = interceptor.ResolveSessionContext();

        Assert.Equal(string.Empty, resolvedTenant);
        Assert.Equal(string.Empty, resolvedUser);
        Assert.Equal("off", bypassRls);
    }

    [Fact]
    public void ResolveSessionContext_ForBackgroundWorkerWithoutHttpContext_EnablesSystemBypass()
    {
        var interceptor = new TenantRlsConnectionInterceptor(
            new StubCurrentUserService { IsAuthenticated = false },
            new StubHttpContextAccessor { HttpContext = null });

        var (resolvedTenant, resolvedUser, bypassRls) = interceptor.ResolveSessionContext();

        Assert.Equal(string.Empty, resolvedTenant);
        Assert.Equal(string.Empty, resolvedUser);
        Assert.Equal("on", bypassRls);
    }
}
