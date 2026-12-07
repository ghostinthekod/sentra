using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sentra.ServiceDefaults;

namespace Sentra.Tests.EndToEnd;

/// <summary>ADR 0024: a host with sign-in on but no directory to check tokens against refuses to start, rather than run open.</summary>
public sealed class SignInOptionsTests
{
    [Fact]
    public async Task A_host_with_sign_in_on_and_no_directory_named_does_not_start()
    {
        using var host = HostWith([]);

        var refused = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Authentication:Authority", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_with_sign_in_turned_off_starts_without_a_directory()
    {
        using var host = HostWith(["--Authentication:Enabled=false"]);

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_host_with_a_directory_named_starts()
    {
        using var host = HostWith(["--Authentication:Authority=https://login.sentra.test/tests/v2.0", "--Authentication:Audience=api://sentra-tests"]);

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    private static IHost HostWith(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.AddSentraSignIn();
        return builder.Build();
    }
}
