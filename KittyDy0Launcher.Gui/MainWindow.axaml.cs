using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CmlLib.Core.Auth;
using KittyDy0Launcher;

namespace KittyDy0Launcher.Gui;

public partial class MainWindow : Window
{
    private readonly VersionCatalog _catalog = new();
    private readonly AppConfig _config;
    private readonly MicrosoftAuth _microsoftAuth = new();
    private readonly ObservableCollection<string> _logs = new();
    private readonly List<Instance> _instances = new();
    private MSession? _microsoftSession;
    private CancellationTokenSource? _operationCts;
    private Instance? _selected;
    private int _lastProgressBucket = -1;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        _config = AppConfig.Load();
        LogList.ItemsSource = _logs;
        PlayerNameBox.Text = string.IsNullOrWhiteSpace(_config.PlayerName) ? "Player" : _config.PlayerName;
        AuthModePicker.SelectedIndex = _config.AuthMode == AuthMode.Microsoft ? 1 : 0;
        ArchitectureText.Text = $"macOS · {RuntimeInformation.OSArchitecture}";
        Opened += OnWindowOpened;
        Closed += (_, _) =>
        {
            _operationCts?.Cancel();
            _operationCts?.Dispose();
        };
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        AppPaths.EnsureAll();
        RefreshInstances();
        await RefreshVersionsAsync();
        try
        {
            _microsoftSession = await _microsoftAuth.TrySilentAsync();
            if (_microsoftSession != null)
                Log($"Đã khôi phục phiên Microsoft: {_microsoftSession.Username}");
        }
        catch (Exception ex) { Log("Không khôi phục được phiên Microsoft: " + ex.Message); }
    }

    private void RefreshInstances()
    {
        _instances.Clear();
        _instances.AddRange(InstanceStore.LoadAll());
        InstanceList.ItemsSource = _instances
            .Select(i => $"{i.Name}  ·  {i.VersionId}{(string.IsNullOrWhiteSpace(i.LoaderType) ? "" : "  ·  " + LoaderInstaller.Label(i.LoaderType))}")
            .ToList();

        if (_instances.Count > 0)
        {
            var preferred = _instances.FindIndex(i => i.Id == _config.LastInstanceId);
            InstanceList.SelectedIndex = preferred >= 0 ? preferred : 0;
        }
        else
        {
            _selected = null;
            SelectedInstanceText.Text = "Chưa có instance";
            SelectedInstanceMeta.Text = "Tạo mới hoặc nhập modpack để bắt đầu.";
        }
    }

    private async Task RefreshVersionsAsync()
    {
        SetBusy(true, "Đang tải danh sách phiên bản Minecraft...");
        try
        {
            var source = await _catalog.LoadAsync();
            var releases = _catalog.All.Where(v => v.Type == "release").Select(v => v.Id).ToList();
            VersionPicker.ItemsSource = releases;
            if (releases.Count > 0) VersionPicker.SelectedItem = releases[0];
            Log($"Đã tải {releases.Count} bản release ({source}).");
        }
        catch (Exception ex) { Log("Lỗi danh sách phiên bản: " + ex.Message); }
        finally { SetBusy(false, "Sẵn sàng"); }
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await RefreshVersionsAsync();

    private void OnInstanceSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (InstanceList.SelectedIndex < 0 || InstanceList.SelectedIndex >= _instances.Count) return;
        _selected = _instances[InstanceList.SelectedIndex];
        _selected.IsInstalled = VersionCatalog.IsInstalled(_selected.VersionId);
        SelectedInstanceText.Text = _selected.Name;
        SelectedInstanceMeta.Text = $"{_selected.VersionId}  ·  {(_selected.IsInstalled ? "Đã tải game" : "Sẽ tải khi chơi")}" +
            (string.IsNullOrWhiteSpace(_selected.LoaderType) ? "" : $"  ·  {LoaderInstaller.Label(_selected.LoaderType)} {_selected.LoaderVersion}");
        AutoJoinBox.IsChecked = _selected.AutoJoin;
        _config.LastInstanceId = instance.Id;
        _config.Save();
    }

    private void OnCreateInstanceClick(object? sender, RoutedEventArgs e)
    {
        var version = VersionPicker.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(version))
        {
            SetStatus("Hãy tải danh sách phiên bản trước.");
            return;
        }

        var name = string.IsNullOrWhiteSpace(InstanceNameBox.Text) ? $"Minecraft {version}" : InstanceNameBox.Text.Trim();
        if (_instances.Any(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            name += " " + DateTime.Now.ToString("HHmm");

        var instance = new Instance
        {
            Name = name,
            VersionId = version,
            RamMb = Math.Clamp(_config.DefaultRamMb, 2048, 32768)
        };

        // Save trước khi cài bất kỳ file nào để ổn định ID và GameDir của instance.
        InstanceStore.Save(instance);
        Log($"Đã tạo instance: {instance.Name} ({instance.VersionId}).");
        InstanceNameBox.Text = "";
        RefreshInstances();
        InstanceList.SelectedIndex = _instances.FindIndex(i => i.Id == instance.Id);
    }

    private async void OnImportModpackClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var options = new FilePickerOpenOptions
        {
            Title = "Chọn modpack Minecraft",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Modpack") { Patterns = new[] { "*.mrpack", "*.zip" } },
                new FilePickerFileType("Tất cả file") { Patterns = new[] { "*" } }
            }
        };

        var files = await StorageProvider.OpenFilePickerAsync(options);
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;

        SetBusy(true, "Đang đọc modpack...");
        _operationCts = new CancellationTokenSource();
        try
        {
            var info = ModpackInstaller.Inspect(path);
            if (string.IsNullOrWhiteSpace(info.McVersion) && info.Kind != ModpackKind.Plain)
                throw new InvalidDataException("Modpack không có phiên bản Minecraft hợp lệ.");

            var version = string.IsNullOrWhiteSpace(info.McVersion)
                ? (VersionPicker.SelectedItem as string ?? "1.21.1")
                : info.McVersion;
            var name = string.IsNullOrWhiteSpace(info.Name) ? Path.GetFileNameWithoutExtension(path) : info.Name;
            var instance = new Instance
            {
                Name = name,
                VersionId = version,
                RamMb = Math.Clamp(_config.DefaultRamMb, 2048, 32768)
            };

            // Cố định thư mục dữ liệu trước khi giải nén/tải mod, tránh cài vào sai ID thư mục.
            InstanceStore.Save(instance);
            RefreshInstances();
            InstanceList.SelectedIndex = _instances.FindIndex(i => i.Id == instance.Id);

            var ct = _operationCts.Token;
            if (!string.IsNullOrWhiteSpace(info.LoaderType))
            {
                var loader = new LoaderInstaller(Log);
                var launchId = await loader.InstallAsync(
                    info.LoaderType,
                    info.McVersion,
                    info.LoaderVersion,
                    async token =>
                    {
                        var javaMajor = await _catalog.GetRequiredJavaMajorAsync(info.McVersion, token);
                        return await new JavaManager(Log).ResolveAsync(
                            javaMajor, JavaSourceKind.Auto, "", ReportProgress, token) ?? "java";
                    },
                    ReportProgress,
                    ct);

                instance.LoaderType = info.LoaderType;
                instance.LoaderVersion = info.LoaderVersion;
                instance.LaunchId = launchId;
                InstanceStore.Save(instance);
            }

            var installer = new ModpackInstaller(Log, _config.CurseForgeApiKey);
            var result = await installer.InstallAsync(path, info, instance.GameDir, ReportProgress, ct);
            InstanceStore.Save(instance);
            RefreshInstances();
            InstanceList.SelectedIndex = _instances.FindIndex(i => i.Id == instance.Id);

            Log($"Đã nhập modpack: {result.Installed} file được cài vào {instance.GameDir}.");
            foreach (var warning in result.Warnings) Log("Cảnh báo: " + warning);
            SetStatus($"Đã nhập {name}. Mở thư mục instance để kiểm tra file.");
        }
        catch (OperationCanceledException) { Log("Đã hủy thao tác."); }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "mac-modpack");
            Log("Lỗi nhập modpack: " + ex.Message);
            SetStatus("Không thể nhập modpack. Xem nhật ký để biết chi tiết.");
        }
        finally
        {
            _operationCts?.Dispose();
            _operationCts = null;
            SetBusy(false, "Sẵn sàng");
            TaskProgress.Value = 100;
        }
    }

    private async void OnMicrosoftLoginClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetBusy(true, "Đang mở đăng nhập Microsoft...");
        try
        {
            _microsoftSession = await _microsoftAuth.SignInAsync();
            _config.AuthMode = AuthMode.Microsoft;
            _config.MicrosoftName = _microsoftSession.Username;
            _config.Save();
            AuthModePicker.SelectedIndex = 1;
            Log($"Đã đăng nhập Microsoft: {_microsoftSession.Username}");
            SetStatus("Tài khoản Microsoft đã sẵn sàng.");
        }
        catch (Exception ex)
        {
            Log("Đăng nhập Microsoft thất bại: " + ex.Message);
            SetStatus("Đăng nhập Microsoft chưa thành công.");
        }
        finally { SetBusy(false, "Sẵn sàng"); }
    }

    private async void OnLaunchClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var instance = _selected;
        if (instance == null)
        {
            SetStatus("Hãy chọn hoặc tạo một instance trước.");
            return;
        }

        var playerName = (PlayerNameBox.Text ?? "").Trim();
        var useMicrosoft = AuthModePicker.SelectedIndex == 1;
        if (!useMicrosoft && (playerName.Length is < 3 or > 16 || playerName.Any(c => !char.IsLetterOrDigit(c) && c != '_')))
        {
            SetStatus("Tên offline phải dài 3–16 ký tự, chỉ gồm chữ, số và dấu gạch dưới.");
            return;
        }

        instance.AutoJoin = AutoJoinBox.IsChecked == true;
        InstanceStore.Save(instance);
        _config.PlayerName = playerName;
        _config.AuthMode = useMicrosoft ? AuthMode.Microsoft : AuthMode.Offline;
        _config.LastInstanceId = _selected.Id;
        _config.Save();

        SetBusy(true, "Đang chuẩn bị Minecraft...");
        _operationCts = new CancellationTokenSource();
        try
        {
            MSession session;
            if (useMicrosoft)
            {
                var microsoftSession = _microsoftSession
                    ?? await _microsoftAuth.TrySilentAsync()
                    ?? await _microsoftAuth.SignInAsync();
                _microsoftSession = microsoftSession;
                session = microsoftSession;
            }
            else
            {
                session = MSession.CreateOfflineSession(playerName);
            }

            var runner = new GameRunner(_catalog, Log);
            var process = await runner.LaunchAsync(instance, session, null, _config, ReportProgress, _operationCts.Token);
            Log($"Minecraft đã khởi chạy (PID {process.Id}).");
            process.Exited += (_, _) => Log($"Minecraft đã đóng (exit code {process.ExitCode}).");
            SetStatus("Minecraft đang chạy. Bạn có thể quay lại launcher.");
        }
        catch (OperationCanceledException) { SetStatus("Đã hủy khởi chạy."); }
        catch (Exception ex)
        {
            CrashLog.Write(ex, "mac-launch");
            Log("Không thể khởi chạy: " + ex.Message);
            SetStatus("Khởi chạy thất bại. Hãy xem nhật ký.");
        }
        finally
        {
            _operationCts?.Dispose();
            _operationCts = null;
            SetBusy(false, "Sẵn sàng");
        }
    }

    private async void OnInstallJavaClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetBusy(true, "Đang cài Java 21...");
        _operationCts = new CancellationTokenSource();
        try
        {
            var exe = await new JavaManager(Log).ResolveAsync(
                21, JavaSourceKind.Auto, "", ReportProgress, _operationCts.Token);
            Log(exe == null ? "Minecraft sẽ dùng Java do Mojang quản lý." : "Java 21 đã sẵn sàng: " + exe);
            SetStatus("Java 21 đã sẵn sàng.");
        }
        catch (Exception ex)
        {
            Log("Không cài được Java: " + ex.Message);
            SetStatus("Cài Java thất bại.");
        }
        finally
        {
            _operationCts?.Dispose();
            _operationCts = null;
            SetBusy(false, "Sẵn sàng");
        }
    }

    private void OnOpenGameFolderClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) { SetStatus("Chưa chọn instance."); return; }
        try
        {
            Directory.CreateDirectory(_selected.GameDir);
            Platform.OpenPath(_selected.GameDir);
        }
        catch (Exception ex) { Log("Không mở được thư mục game: " + ex.Message); }
    }

    private void OnOpenDataClick(object? sender, RoutedEventArgs e)
    {
        try { Platform.OpenPath(AppPaths.Root); }
        catch (Exception ex) { Log("Không mở được thư mục dữ liệu: " + ex.Message); }
    }

    private void OnOpenServerClick(object? sender, RoutedEventArgs e) => Platform.OpenUrl("https://kittydy0.online");

    private void OnFocusInstancesClick(object? sender, RoutedEventArgs e) => InstanceList.Focus();

    private void ReportProgress(double value, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (value >= 0) TaskProgress.Value = Math.Clamp(value, 0, 100);
            SetStatus(message);
            var bucket = (int)Math.Clamp(value, 0, 100) / 10;
            if (bucket != _lastProgressBucket)
            {
                _lastProgressBucket = bucket;
                Log(message);
            }
        });
    }

    private void Log(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _logs.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
            while (_logs.Count > 180) _logs.RemoveAt(0);
        });
    }

    private void SetStatus(string message) => Dispatcher.UIThread.Post(() => StatusText.Text = message);

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        Dispatcher.UIThread.Post(() =>
        {
            LaunchButton.IsEnabled = !busy;
            LoginButton.IsEnabled = !busy;
            RefreshButton.IsEnabled = !busy;
            ImportButton.IsEnabled = !busy;
            CreateButton.IsEnabled = !busy;
            StatusText.Text = status;
            if (!busy) TaskProgress.Value = 0;
        });
    }
}
