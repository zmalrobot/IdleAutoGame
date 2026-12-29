using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IdleAutoGame.Application.Services;
using IdleAutoGame.Core.Enums;
using IdleAutoGame.Core.Interfaces;
using IdleAutoGame.Core.Models;

namespace IdleAutoGame.Presentation.ViewModels;

/// <summary>
/// Display model wrapping a detected device with live active indicator.
/// </summary>
public sealed partial class DeviceDisplayItem : ObservableObject
{
    public DeviceInfo Device { get; }

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private DeviceState _state;

    [ObservableProperty]
    private string? _screenResolution;

    public string Serial => Device.Serial;
    public string DisplayName => Device.DisplayName;
    public ConnectionType ConnectionType => Device.ConnectionType;

    public DeviceDisplayItem(DeviceInfo device, bool isActive)
    {
        Device = device ?? throw new ArgumentNullException(nameof(device));
        _isActive = isActive;
        _state = device.State;
        _screenResolution = device.ScreenResolution.ToString();
    }
}

public partial class DeviceSelectionViewModel : ViewModelBase
{
    private readonly IDeviceDiscovery _discovery;
    private readonly IDeviceConnectionManager _connectionManager;
    private readonly IConfigurationService _configService;
    private readonly IActiveContextService _activeContext;
    private readonly DeviceService? _deviceService;
    private readonly IExecutionStateGuard? _guard;

    [ObservableProperty]
    private bool _isExecutionLocked;

    [ObservableProperty]
    private ObservableCollection<DeviceDisplayItem> _devices = new();

    [ObservableProperty]
    private DeviceDisplayItem? _selectedDevice;

    [ObservableProperty]
    private string _activeDeviceName = "Nessuno";

    [ObservableProperty]
    private string _activeSerial = "None";

    [ObservableProperty]
    private string _activeConnectionType = "N/A";

    [ObservableProperty]
    private string _activeDeviceStatus = "Non connesso";

    [ObservableProperty]
    private bool _hasActiveDevice;

    [ObservableProperty]
    private string _wirelessHost = "192.168.1.";

    [ObservableProperty]
    private int _wirelessPort = 5555;

    [ObservableProperty]
    private string _pairingCode = string.Empty;

    [ObservableProperty]
    private string _statusMessage = "Select a device to set as active.";

    [ObservableProperty]
    private bool _isBusy;

    public DeviceSelectionViewModel(
        IDeviceDiscovery discovery,
        IDeviceConnectionManager connectionManager,
        IConfigurationService configService,
        IActiveContextService activeContext,
        DeviceService? deviceService = null,
        IExecutionStateGuard? guard = null)
    {
        _discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
        _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        _activeContext = activeContext ?? throw new ArgumentNullException(nameof(activeContext));
        _deviceService = deviceService;
        _guard = guard;

        if (_guard != null)
        {
            _isExecutionLocked = _guard.IsExecutionLocked;
            _guard.StateChanged += (_, e) =>
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    IsExecutionLocked = e.IsExecutionLocked;
                });
            };
        }

        _activeContext.ContextChanged += OnActiveContextChanged;
        SyncFromActiveContext();
    }

    private void OnActiveContextChanged(object? sender, ActiveContextChangedEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(SyncFromActiveContext);
    }

    private void SyncFromActiveContext()
    {
        var active = _activeContext.ActiveDevice;
        ActiveDeviceName = active.DisplayName;
        ActiveSerial = active.Serial;
        ActiveConnectionType = active.ConnectionType.ToString();
        ActiveDeviceStatus = active.State.ToString();
        HasActiveDevice = !string.IsNullOrWhiteSpace(active.Serial) && active.Serial != "None";

        foreach (var item in Devices)
        {
            item.IsActive = string.Equals(item.Serial, active.Serial, StringComparison.OrdinalIgnoreCase);
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task RefreshDevicesAsync()
    {
        IsBusy = true;
        StatusMessage = "Scansione dispositivi ADB (USB e Wireless)...";

        try
        {
            var list = await _discovery.GetDevicesAsync();
            Devices.Clear();

            var currentActiveSerial = _activeContext.ActiveDevice.Serial;
            foreach (var d in list)
            {
                var isActive = string.Equals(d.Serial, currentActiveSerial, StringComparison.OrdinalIgnoreCase);
                Devices.Add(new DeviceDisplayItem(d, isActive));
            }

            // Restore selection by Serial or first online device
            SelectedDevice = Devices.FirstOrDefault(d => d.Serial == currentActiveSerial)
                             ?? Devices.FirstOrDefault(d => d.Device.State is DeviceState.Ready or DeviceState.Connected)
                             ?? Devices.FirstOrDefault();

            // If no active device was set yet, activate the selected one
            if (!HasActiveDevice && SelectedDevice != null && SelectedDevice.Device.State is DeviceState.Ready or DeviceState.Connected)
            {
                await _activeContext.SetActiveDeviceAsync(SelectedDevice.Device);
            }

            StatusMessage = Devices.Count > 0
                ? $"Found {Devices.Count} connected device(s)."
                : "No device detected. Make sure USB debugging is enabled on the phone and the cable is connected.";
        }
        catch (Exception ex)
        {
            var msg = ex.Message.Contains("5037") || ex.Message.Contains("refused", StringComparison.OrdinalIgnoreCase)
                ? "Cannot communicate with the local ADB daemon (port 5037). Make sure ADB is installed and the USB cable is plugged in."
                : $"Device detection error: {ex.Message}";
            StatusMessage = msg;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task SetActiveDeviceItemAsync(DeviceDisplayItem? item)
    {
        if (item == null) return;
        SelectedDevice = item;
        await SaveSelectionAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task SaveSelectionAsync()
    {
        if (SelectedDevice == null)
        {
            StatusMessage = "Select a device.";
            return;
        }

        if (_guard != null && _guard.IsExecutionLocked)
        {
            var check = _guard.CanChangeDevice(SelectedDevice.Serial);
            if (!check.IsAllowed)
            {
                StatusMessage = check.Message;
                return;
            }
        }

        if (SelectedDevice.Device.State == DeviceState.Unauthorized)
        {
            StatusMessage = $"Cannot activate '{SelectedDevice.DisplayName}': device unauthorized. Accept the RSA debug popup on the phone screen.";
            return;
        }

        if (SelectedDevice.Device.State is DeviceState.Offline or DeviceState.Unreachable)
        {
            StatusMessage = $"Cannot activate '{SelectedDevice.DisplayName}': state {SelectedDevice.Device.State}. Reconnect the USB cable or the wireless network.";
            return;
        }

        var current = _configService.Current;
        current.Device.DefaultDeviceSerial = SelectedDevice.Serial;
        await _configService.UpdateSettingsAsync(current);

        if (_deviceService != null)
        {
            try
            {
                await _deviceService.SelectDeviceAsync(SelectedDevice.Serial);
            }
            catch
            {
                // Defer error handling
            }
        }

        await _activeContext.SetActiveDeviceAsync(SelectedDevice.Device);
        StatusMessage = $"Device '{SelectedDevice.DisplayName}' set as ACTIVE.";
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task VerifyDeviceAsync()
    {
        if (SelectedDevice == null)
        {
            StatusMessage = "Select a device to verify.";
            return;
        }

        IsBusy = true;
        StatusMessage = $"Verifying device '{SelectedDevice.DisplayName}'...";

        try
        {
            if (_deviceService != null)
            {
                var result = await _deviceService.VerifyDeviceAsync(SelectedDevice.Serial);
                if (result.IsSuccess)
                {
                    SelectedDevice.State = DeviceState.Ready;
                    if (result.ScreenResolution != null)
                    {
                        SelectedDevice.ScreenResolution = result.ScreenResolution.ToString();
                    }
                    StatusMessage = $"Verification complete: {SelectedDevice.DisplayName} responds correctly (Resolution: {SelectedDevice.ScreenResolution}).";
                }
                else
                {
                    StatusMessage = $"Verification failed: {result.Message}";
                }
            }
            else
            {
                var responsive = await _connectionManager.IsDeviceResponsiveAsync(SelectedDevice.Serial);
                StatusMessage = responsive
                    ? $"Device '{SelectedDevice.DisplayName}' responds to ADB commands."
                    : $"Device '{SelectedDevice.DisplayName}' does not respond to the ADB ping.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error during verification: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task ConnectWirelessAsync()
    {
        if (_guard != null && _guard.IsExecutionLocked)
        {
            var check = _guard.CanChangeDevice($"{WirelessHost}:{WirelessPort}");
            if (!check.IsAllowed)
            {
                StatusMessage = check.Message;
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(WirelessHost))
        {
            StatusMessage = "Enter a valid IP address or hostname.";
            return;
        }

        IsBusy = true;
        StatusMessage = $"Connecting to {WirelessHost}:{WirelessPort}...";

        try
        {
            var success = await _connectionManager.ConnectWirelessAsync(WirelessHost, WirelessPort);
            if (success)
            {
                StatusMessage = $"Connesso a {WirelessHost}:{WirelessPort} con successo.";
                await RefreshDevicesAsync();
            }
            else
            {
                StatusMessage = $"Connection to {WirelessHost}:{WirelessPort} failed. Check IP and port.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Connection error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    public async Task PairWirelessAsync()
    {
        if (_guard != null && _guard.IsExecutionLocked)
        {
            var check = _guard.CanChangeDevice($"{WirelessHost}:{WirelessPort}");
            if (!check.IsAllowed)
            {
                StatusMessage = check.Message;
                return;
            }
        }

        if (string.IsNullOrWhiteSpace(WirelessHost) || string.IsNullOrWhiteSpace(PairingCode))
        {
            StatusMessage = "Host and pairing code are required for wireless pairing.";
            return;
        }

        IsBusy = true;
        StatusMessage = $"Accoppiamento con {WirelessHost}:{WirelessPort}...";

        try
        {
            var success = await _connectionManager.PairWirelessAsync(WirelessHost, WirelessPort, PairingCode);
            StatusMessage = success ? "Pairing completed successfully! You can now connect." : "Pairing failed. Check the 6-digit code.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error during pairing: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
