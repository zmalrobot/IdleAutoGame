using FluentAssertions;
using IdleAutoGame.Application.Actions;
using IdleAutoGame.Application.Engine;
using IdleAutoGame.Application.Services;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Presentation;
using IdleAutoGame.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Infrastructure;

/// <summary>
/// Integration tests verifying that the real DI container configured in App.axaml.cs
/// resolves all application singletons, ViewModels, and services without runtime errors.
/// </summary>
public sealed class DependencyInjectionContainerTests
{
    [Fact]
    public void AppConfigureServices_BuildsProviderAndResolvesAllCoreServices()
    {
        var services = new ServiceCollection();

        // 1. Configure services exactly as the production application does
        App.ConfigureServices(services);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = false,
            ValidateScopes = true
        });

        // 2. Resolve Configuration and Persistence
        var configService = provider.GetService<IConfigurationService>();
        configService.Should().NotBeNull("IConfigurationService must be registered and resolvable");
        configService!.Current.Automation.EnableFastLoop.Should().BeTrue("FastLoop must be enabled by default in AppSettings");

        var settingsRepo = provider.GetService<ISettingsRepository>();
        settingsRepo.Should().NotBeNull("ISettingsRepository must be registered");

        var sessionRepo = provider.GetService<ISessionRepository>();
        sessionRepo.Should().NotBeNull("ISessionRepository must be registered");

        // 3. Resolve Games Layer & Registry
        var gameRegistry = provider.GetService<IGameRegistry>();
        gameRegistry.Should().NotBeNull("IGameRegistry must be registered");
        gameRegistry!.GetById("tap-titans-2").Should().NotBeNull("Tap Titans 2 must be registered in IGameRegistry");

        // 4. Resolve Device and Action Layer
        var deviceController = provider.GetService<IDeviceController>();
        deviceController.Should().NotBeNull("IDeviceController must be registered");

        var actionExecutor = provider.GetService<IActionExecutor>();
        actionExecutor.Should().NotBeNull("IActionExecutor must be registered");

        // 5. Resolve Automation Engine
        var engine = provider.GetService<IAutomationEngine>();
        engine.Should().NotBeNull("IAutomationEngine must be registered and constructible");

        // 6. Resolve Presentation ViewModels
        var dashboardVm = provider.GetService<DashboardViewModel>();
        dashboardVm.Should().NotBeNull("DashboardViewModel must be resolvable from DI");
        dashboardVm!.EnableFastLoop.Should().BeTrue("DashboardViewModel must reflect FastLoop enabled state");

        var detailsVm = provider.GetService<AiDecisionDetailsViewModel>();
        detailsVm.Should().NotBeNull("AiDecisionDetailsViewModel must be resolvable from DI");

        var mainVm = provider.GetService<MainWindowViewModel>();
        mainVm.Should().NotBeNull("MainWindowViewModel must be resolvable from DI");
    }
}
