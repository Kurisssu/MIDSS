using System.Security.Claims;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Midss.Api.Controllers;
using Midss.Api.Security;
using Midss.Core.Contracts.Users;
using Midss.Core.Options;
using Midss.Core.Services;
using Midss.Infrastructure.Data;
using Midss.Infrastructure.Identity;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Users;

/// <summary>
/// What an invitation does when the e-mail cannot be sent: in Development the account is kept
/// and the activation link is returned (so it can be handed over by hand); anywhere else the
/// account is rolled back and the link is never returned.
/// </summary>
public sealed class UsersControllerInviteTests
{
    private const string Email = "doctor@test.local";
    private static readonly Guid Institution = Guid.NewGuid();

    [Fact]
    public async Task Invite_EmailFails_InDevelopment_KeepsAccountAndReturnsItsLink()
    {
        await using var services = await BuildServicesAsync();
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var response = Value(await Controller(scope.ServiceProvider, Environments.Development)
            .Invite(new InviteUserRequest(Email, "Dr. Test", MidssRoles.Doctor, Institution)));

        Assert.False(response.EmailSent);
        var user = await users.FindByEmailAsync(Email);
        Assert.NotNull(user);
        Assert.False(user!.IsActive);
        Assert.Equal(user.Id, response.UserId);
        Assert.NotNull(response.FallbackLink);
        Assert.StartsWith("https://localhost:5001/set-password?", response.FallbackLink);
        Assert.Contains($"userId={user.Id}", response.FallbackLink);
    }

    [Fact]
    public async Task Invite_EmailFails_OutsideDevelopment_RollsBackAccountAndHidesLink()
    {
        await using var services = await BuildServicesAsync();
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var response = Value(await Controller(scope.ServiceProvider, Environments.Production)
            .Invite(new InviteUserRequest(Email, "Dr. Test", MidssRoles.Doctor, Institution)));

        Assert.False(response.EmailSent);
        Assert.Null(response.FallbackLink);
        Assert.Equal(Guid.Empty, response.UserId);
        Assert.Null(await users.FindByEmailAsync(Email));
    }

    private static async Task<ServiceProvider> BuildServicesAsync()
    {
        var tenant = new FakeTenantContext(isSuperAdmin: true);
        var databaseName = Guid.NewGuid().ToString();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton<ITenantContext>(tenant);
        services.AddScoped(_ => TestDb.Create(tenant, databaseName));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        await roles.CreateAsync(new IdentityRole<Guid>(MidssRoles.Doctor));
        return provider;
    }

    private static UsersController Controller(IServiceProvider services, string environment)
    {
        var smtp = Options.Create(new SmtpOptions { WebBaseUrl = "https://localhost:5001" });
        var admin = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, MidssRoles.SuperAdmin), new Claim(ClaimTypes.Email, "superadmin@test.local")], "test"));

        return new UsersController(
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<AppDbContext>(),
            services.GetRequiredService<ITenantContext>(),
            new FailingEmailService(),
            smtp,
            NullLogger<UsersController>.Instance,
            new TestEnvironment(environment))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = admin } }
        };
    }

    private static InviteUserResponse Value(ActionResult<InviteUserResponse> result) =>
        Assert.IsType<InviteUserResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);

    private sealed class FailingEmailService : IEmailService
    {
        public Task<bool> SendInvitationAsync(string recipientEmail, string? recipientName, string invitationLink,
            string invitedByDisplay, DateTime expiresAtUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class TestEnvironment(string environmentName) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Midss.Api";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
