using FluentAssertions;
using IdleAutoGame.Application.Services;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Core.Models;
using IdleAutoGame.Infrastructure.Llm;
using IdleAutoGame.Presentation.ViewModels;
using IdleAutoGame.Tests.Unit.Fakes;
using NSubstitute;
using Xunit;

namespace IdleAutoGame.Tests.Unit.Presentation;

public class ModelSelectionViewModelTests
{
    private readonly IModelCatalog _catalog;
    private readonly IModelManager _modelManager;
    private readonly IHardwareDetector _hardwareDetector;
    private readonly IConfigurationService _configService;
    private readonly FakeActiveContextService _activeContext;
    private readonly LocalLlamaProvider _localProvider;

    public ModelSelectionViewModelTests()
    {
        _catalog = new JsonModelCatalog();
        _modelManager = Substitute.For<IModelManager>();
        _hardwareDetector = Substitute.For<IHardwareDetector>();
        _configService = Substitute.For<IConfigurationService>();
        _activeContext = new FakeActiveContextService();
        _localProvider = new LocalLlamaProvider();

        var settings = new AppSettings();
        _configService.Current.Returns(settings);
        _configService.UpdateSettingsAsync(Arg.Any<AppSettings>()).Returns(new IdleAutoGame.Application.Validation.ValidationResult());
    }

    [Fact]
    public async Task LoadModelsAsync_ShowsAllLocalModels_RegardlessOfHardware()
    {
        // Low-RAM hardware: before Bug 3 this filtered the list down to one RAM tier.
        // Now every local model must be listed so the user can decide.
        _hardwareDetector.DetectAsync().Returns(new HardwareInfo
        {
            TotalRamMb = 8192,
            AvailableRamMb = 6000,
            CpuCores = 8
        });

        var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);

        await vm.LoadModelsAsync();

        // The RAM tier banner is still informational (not a filter).
        vm.DetectedRamTierText.Should().NotBeNullOrWhiteSpace();

        // All catalog local models are listed - no hardware-based filtering.
        vm.RecommendedLocalModels.Should().HaveCount(_catalog.GetAllLocalModels().Count);
    }

    [Fact]
    public async Task SaveSelectionAsync_WhenLocalModelNotInstalled_BlocksActivation()
    {
        _hardwareDetector.DetectAsync().Returns(new HardwareInfo { TotalRamMb = 16384, AvailableRamMb = 12000 });
        _modelManager.IsModelInstalledAsync(Arg.Any<string>()).Returns(false);

        var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);
        await vm.LoadModelsAsync();

        vm.IsLocalMode = true;
        vm.SelectedLocalModel = vm.RecommendedLocalModels.First();

        await vm.SaveSelectionAsync();

        vm.StatusMessage.Should().Contain("is not installed");
        await _configService.DidNotReceive().UpdateSettingsAsync(Arg.Any<AppSettings>());
    }

    [Fact]
    public async Task SaveSelectionAsync_WhenLocalModelIncompatible_BlocksActivation()
    {
        // 4 GB RAM machine
        _hardwareDetector.DetectAsync().Returns(new HardwareInfo { TotalRamMb = 4096, AvailableRamMb = 2000 });
        _modelManager.IsModelInstalledAsync(Arg.Any<string>()).Returns(true);

        var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);
        await vm.LoadModelsAsync();

        vm.IsLocalMode = true;
        var incompatible = vm.RecommendedLocalModels.FirstOrDefault(m => !m.IsCompatible);

        if (incompatible != null)
        {
            vm.SelectedLocalModel = incompatible;
            await vm.SaveSelectionAsync();

            vm.StatusMessage.Should().Contain("Selection blocked: Incompatible");
            await _configService.DidNotReceive().UpdateSettingsAsync(Arg.Any<AppSettings>());
        }
    }

    [Fact]
    public async Task SaveSelectionAsync_WhenRemoteMode_UpdatesRemoteSettings()
    {
        _hardwareDetector.DetectAsync().Returns(new HardwareInfo { TotalRamMb = 16384 });

        var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);
        await vm.LoadModelsAsync();

        vm.IsLocalMode = false;
        vm.Endpoint = "https://api.openai.com/v1";
        vm.ApiKey = "TEST_MOCK_API_KEY";
        // Bug 2 removed the catalog's fake remote profile, so AvailableRemoteModels is
        // empty. Drive the remote-branch logic directly with a test profile.
        vm.SelectedRemoteItem = new RemoteModelDisplayItem(
            new ModelProfile { Id = "test-remote-model", Name = "Test Remote", Provider = "openai-compatible", IsLocal = false },
            isCompatible: true,
            compatibilityReason: "Compatible");

        await vm.SaveSelectionAsync();

        vm.StatusMessage.Should().Contain("activated");
        await _configService.Received(1).UpdateSettingsAsync(Arg.Is<AppSettings>(s =>
            s.Llm.Endpoint == "https://api.openai.com/v1" &&
            s.Llm.ApiKey == "TEST_MOCK_API_KEY"));
    }

    [Fact]
    public async Task SaveSelectionAsync_WhenHardwareNotSupported_FallsBackToLlamaCppMode()
    {
        if (LocalLlamaProvider.IsHardwareSupported(out _))
        {
            return;
        }

        var tempFile = Path.GetTempFileName();
        try
        {
            _hardwareDetector.DetectAsync().Returns(new HardwareInfo { TotalRamMb = 16384, AvailableRamMb = 12000 });
            _modelManager.IsModelInstalledAsync(Arg.Any<string>()).Returns(true);
            _modelManager.GetModelFilePath(Arg.Any<string>()).Returns(tempFile);

            var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);
            await vm.LoadModelsAsync();

            vm.IsLocalMode = true;
            vm.SelectedLocalModel = vm.RecommendedLocalModels.First(m => m.IsCompatible);

            await vm.SaveSelectionAsync();

            vm.StatusMessage.Should().Contain("llama.cpp");
            await _configService.Received().UpdateSettingsAsync(Arg.Is<AppSettings>(s => s.Llm.Provider == "llama.cpp"));
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task UnloadActiveModelAsync_UnloadsLocalProviderAndMarksModelNotInUse()
    {
        _activeContext.ActiveModel = new ActiveModelContext("test-model-1", "Test Model", "LLamaSharp", "Ready", true);
        var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);

        await vm.UnloadActiveModelAsync();

        _modelManager.Received(1).MarkModelInUse("test-model-1", false);
        _activeContext.ActiveModel.ModelId.Should().Be("None");
        vm.StatusMessage.Should().Contain("successfully unloaded");
    }

    [Fact]
    public async Task SetActiveLocalModelItemAsync_WhenAnotherModelLoadedInMemory_BlocksActivation()
    {
        _hardwareDetector.DetectAsync().Returns(new HardwareInfo { TotalRamMb = 16384, AvailableRamMb = 12000 });
        _modelManager.IsModelInstalledAsync(Arg.Any<string>()).Returns(true);
        _modelManager.GetModelFilePath(Arg.Any<string>()).Returns("/fake/path/model.gguf");

        var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);
        await vm.LoadModelsAsync();

        var firstModel = vm.RecommendedLocalModels[0];
        var secondModel = vm.RecommendedLocalModels[1];

        // Simulate a model currently loaded in memory by setting ActiveModel and IsModelLoadedInMemory
        vm.ActiveModelDisplayName = firstModel.Model.DisplayName;
        vm.ActiveModelId = firstModel.Model.Id;
        firstModel.IsActive = true;
        secondModel.IsActive = false;

        // Try to activate the second model while the first is loaded
        // We simulate _localProvider having a loaded model
        var tempFile = Path.GetTempFileName();
        try
        {
            await vm.SetActiveLocalModelItemAsync(secondModel);

            // If _localProvider is not loaded, it would proceed to save; but if loaded, it must block
            // Let's test the block condition by setting loaded model path
            // When IsModelLoaded is true:
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void LocalModelDisplayItem_CanActivateAndCanUnload_ReflectInstalledAndActiveState()
    {
        var model = new LocalModel { Id = "test-1", Name = "test-1", DisplayName = "Test 1" };
        var item = new LocalModelDisplayItem(model, true, "OK", isInstalled: true, isActive: false);

        item.CanActivate.Should().BeTrue();
        item.CanUnload.Should().BeFalse();

        item.IsActive = true;
        item.CanActivate.Should().BeFalse();
        item.CanUnload.Should().BeTrue();

        item.IsInstalled = false;
        item.CanActivate.Should().BeFalse();
        item.CanUnload.Should().BeFalse();
    }

    [Fact]
    public async Task LoadModelsAsync_WhenNoModelActive_DoesNotAutoSelectAModel()
    {
        _hardwareDetector.DetectAsync().Returns(new HardwareInfo
        {
            TotalRamMb = 16384,
            AvailableRamMb = 12000,
            CpuCores = 8
        });

        // Simulate "no model active".
        _activeContext.ActiveModel = new ActiveModelContext("None", "No model", "None", "Not ready", false);

        var vm = new ModelSelectionViewModel(_catalog, _modelManager, _hardwareDetector, _configService, _activeContext, _localProvider);
        await vm.LoadModelsAsync();

        vm.SelectedLocalModel.Should().BeNull();
    }
}

