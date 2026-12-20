using System.Diagnostics;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CmlLib.Core.Auth;
using KittyDy0Launcher;

namespace KittyDy0Launcher.Mac;

/// <summary>
/// Giao diện Avalonia native đa nền tảng. Phần tải Minecraft, Java, mod loader,
/// modpack và đăng nhập dùng chung KittyDy0Launcher.Core.
/// </summary>
public sealed class MainWindow : Window
{
    private const string AppVersion = "6.0.1";
    private readonly VersionCatalog _catalog = new();
    private readonly ModBrowser _mods;
    private readonly MicrosoftAuth _microsoft = new();
    private readonly ElyByAuth _ely = new();
    private AppConfig _config = AppConfig.Load();
    private List<Instance> _instances = new();
    private List<ModHit> _hits = new();
    private Instance? _selected;
    private Process? _game;
    private bool _busy;
    private CancellationTokenSource? _activeCts;

    private readonly ComboBox _instancePicker = new();
    private readonly ComboBox _versionPicker = new();
    private readonly ComboBox _authPicker = new();
    private readonly ComboBox _loaderPicker = new();
    private readonly ComboBox _modSourcePicker = new();
    private readonly ComboBox _modKindPicker = new();
    private readonly TextBox _instanceName = new() { PlaceholderText = "Tên instance" };
    private readonly TextBox _playerName = new() { PlaceholderText = "Tên người chơi (3–16 ký tự)" };
    private readonly TextBox _ram = new() { PlaceholderText = "RAM mặc định, MB" };
    private readonly TextBox _loaderVersion = new() { PlaceholderText = "Phiên bản loader (để trống = mới nhất)" };
    private readonly TextBox _modQuery = new() { PlaceholderText = "Tìm mod, resource pack..." };
    private readonly TextBox _elyUser = new() { PlaceholderText = "Email hoặc tên đăng nhập Ely.by" };
    private readonly TextBox _elyPassword = new() { PlaceholderText = "Mật khẩu", PasswordChar = '●' };
    private readonly TextBox _elyTotp = new() { PlaceholderText = "Mã 2FA (nếu bật)", MaxLength = 6 };
    private readonly ListBox _modResults = new();
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 100, Height = 8 };
    private readonly TextBlock _status = new() { Text = "Đang khởi tạo...", TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _logs = new()
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 280
    };

    private static readonly IBrush Gold = Brush.Parse("#F7B733");
    private static readonly IBrush Orange = Brush.Parse("#F97316");
    private static readonly IBrush Surface = Brush.Parse("#1D1E25");
    private static readonly IBrush Surface2 = Brush.Parse("#252630");
    private static readonly IBrush TextMain = Brush.Parse("#F7F2EB");
    private static readonly IBrush TextMuted = Brush.Parse("#AAA29A");

    public MainWindow()
    {
        Title = "KittyDy0 Launcher";
        Width = 1120;
        Height = 760;
        MinWidth = 880;
        MinHeight = 620;
        Background = Brush.Parse("#101115");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _mods = new ModBrowser(AppendLog, _config.CurseForgeApiKey);
        Content = BuildLayout();
        _playerName.Text = string.IsNullOrWhiteSpace(_config.PlayerName) ? "Steve" : _config.PlayerName;
        _ram.Text = Math.Max(2048, _config.DefaultRamMb).ToString();
        _authPicker.SelectedIndex = (int)_config.AuthMode;
        _authPicker.SelectionChanged += (_, _) =>
        {
            if (_authPicker.SelectedIndex >= 0)
            {
                _config.AuthMode = (AuthMode)_authPicker.SelectedIndex;
                _config.Save();
            }
        };

        RefreshInstances();
        _ = InitializeAsync();
    }

    private Control BuildLayout()
    {
        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            Margin = new Thickness(20)
        };

        var header = new Border
        {
            Background = Surface,
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(22, 16),
            Margin = new Thickness(0, 0, 0, 16),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children =
                {
                    new StackPanel
                    {
                        Spacing = 4,
                        Children =
                        {
                            new TextBlock { Text = "KITTYDY0 NETWORK", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Gold },
                            new TextBlock { Text = "KittyDy0 Launcher", FontSize = 25, FontWeight = FontWeight.Bold, Foreground = TextMain },
                            new TextBlock { Text = "Minecraft Java · kittydy0.online", FontSize = 12, Foreground = TextMuted }
                        }
                    },
                    MakePill("macOS  ·  v" + AppVersion)
                }
            }
        };
        Grid.SetColumn((Control)header.Child!, 0);
        ((Grid)header.Child!).Children.OfType<Control>().Last().SetValue(Grid.ColumnProperty, 1);
        root.Children.Add(header);

        var tabs = new TabControl
        {
            Background = Brushes.Transparent,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        tabs.Items.Add(new TabItem { Header = "Chơi & Instance", Content = BuildHomePage() });
        tabs.Items.Add(new TabItem { Header = "Mods", Content = BuildModsPage() });
        tabs.Items.Add(new TabItem { Header = "Modpack", Content = BuildModpackPage() });
        tabs.Items.Add(new TabItem { Header = "Tài khoản", Content = BuildAccountsPage() });
        tabs.Items.Add(new TabItem { Header = "Cài đặt", Content = BuildSettingsPage() });
        tabs.Items.Add(new TabItem { Header = "Nhật ký", Content = BuildLogsPage() });
        Grid.SetRow(tabs, 1);
        root.Children.Add(tabs);
        return root;
    }

    private Control BuildHomePage()
    {
        var page = PageStack();
        page.Children.Add(Heading("Sẵn sàng vào server", "Quản lý instance độc lập và khởi chạy Minecraft trên macOS."));

        var selectCard = new StackPanel { Spacing = 12 };
        selectCard.Children.Add(Label("INSTANCE ĐANG CHỌN"));
        _instancePicker.MinWidth = 260;
        _instancePicker.SelectionChanged += (_, _) => SelectInstanceFromPicker();
        selectCard.Children.Add(_instancePicker);

        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(MakeButton("Mở thư mục game", Surface2, OpenSelectedGameFolder));
        row.Children.Add(MakeButton("Mở thư mục mods", Surface2, OpenSelectedModsFolder));
        row.Children.Add(MakeButton("Mở dữ liệu launcher", Surface2, () => Platform.OpenPath(AppPaths.Root)));
        selectCard.Children.Add(row);
        page.Children.Add(Card(selectCard));

        var create = new StackPanel { Spacing = 10 };
        create.Children.Add(Label("TẠO INSTANCE MỚI"));
        _instanceName.Text = "Minecraft";
        _versionPicker.MinWidth = 220;
        _instanceName.MinWidth = 220;
        var createRow = new WrapPanel();
        createRow.Children.Add(_instanceName);
        createRow.Children.Add(_versionPicker);
        createRow.Children.Add(MakeButton("Tạo instance", Gold, CreateInstance));
        create.Children.Add(createRow);
        page.Children.Add(Card(create));

        var player = new StackPanel { Spacing = 10 };
        player.Children.Add(Label("TÀI KHOẢN VÀ KHỞI CHẠY"));
        var playerRow = new WrapPanel();
        _playerName.MinWidth = 240;
        playerRow.Children.Add(_playerName);
        playerRow.Children.Add(MakeButton("CHƠI MINECRAFT", Orange, () => _ = LaunchAsync()));
        playerRow.Children.Add(MakeButton("Hủy tác vụ", Surface2, CancelActiveTask));
        player.Children.Add(playerRow);
        player.Children.Add(_progress);
        player.Children.Add(_status);
        page.Children.Add(Card(player));

        var loader = new StackPanel { Spacing = 10 };
        loader.Children.Add(Label("MOD LOADER"));
        var loaderRow = new WrapPanel();
        foreach (var x in new[] { "fabric", "quilt", "forge", "neoforge" }) _loaderPicker.Items.Add(x);
        _loaderPicker.SelectedIndex = 0;
        _loaderPicker.MinWidth = 130;
        _loaderVersion.MinWidth = 240;
        loaderRow.Children.Add(_loaderPicker);
        loaderRow.Children.Add(_loaderVersion);
        loaderRow.Children.Add(MakeButton("Cài mod loader", Surface2, () => _ = InstallLoaderAsync()));
        loader.Children.Add(loaderRow);
        page.Children.Add(Card(loader));

        var actions = new WrapPanel();
        actions.Children.Add(MakeButton("Nhân bản instance", Surface2, DuplicateInstance));
        actions.Children.Add(MakeButton("Xóa instance", Surface2, DeleteInstance));
        page.Children.Add(actions);
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private Control BuildModsPage()
    {
        var page = PageStack();
        page.Children.Add(Heading("Khám phá nội dung", "Tìm và cài mod hoặc resource pack từ Modrinth và CurseForge."));
        var search = new StackPanel { Spacing = 10 };
        foreach (var s in new[] { "Modrinth", "CurseForge" }) _modSourcePicker.Items.Add(s);
        _modSourcePicker.SelectedIndex = 0;
        foreach (var s in new[] { "Mod", "ResourcePack" }) _modKindPicker.Items.Add(s);
        _modKindPicker.SelectedIndex = 0;
        _modQuery.MinWidth = 300;
        var controls = new WrapPanel();
        controls.Children.Add(_modSourcePicker);
        controls.Children.Add(_modKindPicker);
        controls.Children.Add(_modQuery);
        controls.Children.Add(MakeButton("Tìm kiếm", Gold, () => _ = SearchModsAsync()));
        controls.Children.Add(MakeButton("Cài mục đã chọn", Orange, () => _ = InstallSelectedModAsync()));
        search.Children.Add(controls);
        search.Children.Add(_modResults);
        page.Children.Add(Card(search));
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private Control BuildModpackPage()
    {
        var page = PageStack();
        page.Children.Add(Heading("Nhập modpack", "Hỗ trợ Modrinth .mrpack, CurseForge .zip và ZIP có thư mục mods/config."));
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Text = "Modpack sẽ được tạo thành một instance riêng. Launcher tự cài loader khi manifest có khai báo và tải các file theo checksum.",
            Foreground = TextMuted,
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(MakeButton("Chọn file .mrpack / .zip và nhập", Orange, () => _ = PickAndImportModpackAsync()));
        content.Children.Add(_progress);
        content.Children.Add(_status);
        page.Children.Add(Card(content));
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private Control BuildAccountsPage()
    {
        var page = PageStack();
        page.Children.Add(Heading("Tài khoản", "Chọn Offline, Microsoft/Xbox hoặc Ely.by."));
        var auth = new StackPanel { Spacing = 10 };
        foreach (var s in new[] { "Offline", "Microsoft", "Ely.by" }) _authPicker.Items.Add(s);
        auth.Children.Add(Label("CHẾ ĐỘ ĐĂNG NHẬP"));
        auth.Children.Add(_authPicker);
        auth.Children.Add(MakeButton("Đăng nhập Microsoft", Gold, () => _ = MicrosoftSignInAsync()));
        auth.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(_config.MicrosoftName) ? "Microsoft: chưa đăng nhập trên launcher này." : "Microsoft: " + _config.MicrosoftName,
            Foreground = TextMuted,
            TextWrapping = TextWrapping.Wrap
        });
        auth.Children.Add(new Border { Height = 1, Background = Brush.Parse("#3A3B44"), Margin = new Thickness(0, 8) });
        auth.Children.Add(Label("ELY.BY"));
        auth.Children.Add(_elyUser);
        auth.Children.Add(_elyPassword);
        auth.Children.Add(_elyTotp);
        auth.Children.Add(MakeButton("Đăng nhập Ely.by", Surface2, () => _ = ElySignInAsync()));
        auth.Children.Add(MakeButton("Đăng xuất Ely.by", Surface2, () => _ = ElySignOutAsync()));
        auth.Children.Add(new TextBlock
        {
            Text = _ely.Account == null ? "Ely.by: chưa đăng nhập." : "Ely.by: " + _ely.Account.Username,
            Foreground = TextMuted
        });
        page.Children.Add(Card(auth));
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private Control BuildSettingsPage()
    {
        var page = PageStack();
        page.Children.Add(Heading("Cài đặt", "Thiết lập lưu riêng trong thư mục Application Support của macOS."));
        var settings = new StackPanel { Spacing = 12 };
        settings.Children.Add(Label("RAM MẶC ĐỊNH (MB)"));
        settings.Children.Add(_ram);
        settings.Children.Add(MakeButton("Lưu cài đặt", Gold, SaveSettings));
        settings.Children.Add(new TextBlock { Text = "Dữ liệu: " + AppPaths.Root, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap });
        settings.Children.Add(new TextBlock { Text = "Java tự động được tải theo CPU: Intel x64 hoặc Apple Silicon ARM64.", Foreground = TextMuted, TextWrapping = TextWrapping.Wrap });
        page.Children.Add(Card(settings));
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private Control BuildLogsPage()
    {
        var page = PageStack();
        page.Children.Add(Heading("Nhật ký", "Thông tin tải game, Java, mod loader và lỗi trong lúc chạy."));
        page.Children.Add(Card(_logs));
        page.Children.Add(MakeButton("Xóa nhật ký hiển thị", Surface2, () => _logs.Text = ""));
        return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private async Task InitializeAsync()
    {
        await RunBusyAsync("Đang tải danh sách phiên bản Minecraft...", async ct =>
        {
            var source = await _catalog.LoadAsync();
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _versionPicker.Items.Clear();
                foreach (var item in _catalog.All.Where(v => v.Type == "release").Take(250))
                    _versionPicker.Items.Add(item.Id);
                if (_versionPicker.Items.Count > 0) _versionPicker.SelectedIndex = 0;
                SetStatus($"Đã tải danh sách Minecraft ({source}).");
            });
            AppendLog("Đã tải danh sách phiên bản Minecraft: " + source);
        });
    }

    private void RefreshInstances(string? preferredId = null)
    {
        _instances = InstanceStore.LoadAll();
        if (_instances.Count == 0)
        {
            var first = new Instance { Name = "Mặc định", VersionId = "1.21.4", RamMb = _config.DefaultRamMb };
            InstanceStore.Save(first);
            _instances = InstanceStore.LoadAll();
        }

        _instancePicker.Items.Clear();
        foreach (var item in _instances)
            _instancePicker.Items.Add($"{item.Name} · {item.VersionId}{item.LoaderBadge}");

        var target = preferredId ?? _config.LastInstanceId;
        var index = target == null ? 0 : _instances.FindIndex(x => x.Id == target);
        _instancePicker.SelectedIndex = index >= 0 ? index : 0;
        SelectInstanceFromPicker();
    }

    private void SelectInstanceFromPicker()
    {
        var index = _instancePicker.SelectedIndex;
        _selected = index >= 0 && index < _instances.Count ? _instances[index] : null;
        if (_selected != null)
        {
            _config.LastInstanceId = _selected.Id;
            _config.Save();
            SetStatus($"Đã chọn {_selected.Name} · Minecraft {_selected.VersionId}{_selected.LoaderBadge}");
        }
    }

    private void CreateInstance()
    {
        var version = _versionPicker.SelectedItem?.ToString() ?? "1.21.4";
        var name = string.IsNullOrWhiteSpace(_instanceName.Text) ? "Minecraft " + version : _instanceName.Text.Trim();
        var instance = new Instance { Name = name, VersionId = version, RamMb = _config.DefaultRamMb };
        InstanceStore.Save(instance);
        RefreshInstances(instance.Id);
        AppendLog($"Đã tạo instance {instance.Name} ({version}).");
    }

    private async Task LaunchAsync()
    {
        if (_selected == null) { SetStatus("Hãy chọn hoặc tạo instance trước."); return; }
        await RunBusyAsync("Đang chuẩn bị Minecraft...", async ct =>
        {
            var player = (_playerName.Text ?? "").Trim();
            MSession session;
            string? extraJvm = null;
            switch (_config.AuthMode)
            {
                case AuthMode.Microsoft:
                    var ms = await _microsoft.TrySilentAsync();
                    if (ms == null || string.IsNullOrWhiteSpace(ms.AccessToken))
                        throw new InvalidOperationException("Chưa có phiên Microsoft. Hãy đăng nhập ở tab Tài khoản.");
                    session = ms;
                    _config.MicrosoftName = ms.Username ?? "";
                    _config.Save();
                    break;
                case AuthMode.ElyBy:
                    var account = await _ely.EnsureValidAsync(ct);
                    var injector = await AuthlibInjector.EnsureAsync(AppendLog, ct);
                    session = new MSession(account.Username, account.AccessToken, account.Uuid);
                    extraJvm = $"\"-javaagent:{injector}=ely.by\"";
                    break;
                default:
                    if (!Regex.IsMatch(player, "^[A-Za-z0-9_]{3,16}$"))
                        throw new InvalidOperationException("Tên Offline phải dài 3–16 ký tự, chỉ gồm chữ, số và dấu gạch dưới.");
                    session = MSession.CreateOfflineSession(player);
                    _config.PlayerName = player;
                    _config.Save();
                    break;
            }

            var proc = await new GameRunner(_catalog, AppendLog).LaunchAsync(
                _selected, session, extraJvm, _config, Report, ct);
            _game = proc;
            _selected.LastPlayed = DateTime.Now;
            _selected.IsInstalled = true;
            InstanceStore.Save(_selected);
            AppendLog("Minecraft đã khởi chạy. Server: kittydy0.online:25191");
            SetStatus("Minecraft đang chạy.");
            proc.Exited += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                SetStatus($"Minecraft đã thoát (mã {proc.ExitCode}).");
                _game = null;
            });
        });
    }

    private async Task InstallLoaderAsync()
    {
        if (_selected == null) { SetStatus("Chưa chọn instance."); return; }
        var type = _loaderPicker.SelectedItem?.ToString() ?? "fabric";
        var mc = _selected.VersionId;
        var version = (_loaderVersion.Text ?? "").Trim();
        await RunBusyAsync("Đang cài mod loader...", async ct =>
        {
            var installer = new LoaderInstaller(AppendLog);
            var launchId = await installer.InstallAsync(type, mc, version,
                async token =>
                {
                    var major = await _catalog.GetRequiredJavaMajorAsync(mc, token);
                    return await new JavaManager(AppendLog).ResolveAsync(major, JavaSourceKind.Auto, "", Report, token)
                           ?? throw new InvalidOperationException("Không tìm thấy Java phù hợp để chạy installer.");
                }, Report, ct);
            _selected.LoaderType = type;
            _selected.LoaderVersion = string.IsNullOrWhiteSpace(version) ? launchId : version;
            _selected.LaunchId = launchId;
            InstanceStore.Save(_selected);
            RefreshInstances(_selected.Id);
            SetStatus($"Đã cài {type} cho Minecraft {mc}.");
        });
    }

    private async Task PickAndImportModpackAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn modpack Minecraft",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Modpack") { Patterns = new[] { "*.mrpack", "*.zip" } }
            }
        });

        if (files.Count == 0) return;
        var path = files[0].Path.LocalPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SetStatus("Không truy cập được file đã chọn.");
            return;
        }

        await RunBusyAsync("Đang phân tích modpack...", async ct =>
        {
            var info = ModpackInstaller.Inspect(path);
            var mc = string.IsNullOrWhiteSpace(info.McVersion)
                ? _versionPicker.SelectedItem?.ToString() ?? "1.21.4"
                : info.McVersion;
            info.McVersion = mc;

            string launchId = "";
            if (!string.IsNullOrWhiteSpace(info.LoaderType))
            {
                var installer = new LoaderInstaller(AppendLog);
                launchId = await installer.InstallAsync(info.LoaderType, mc, info.LoaderVersion,
                    async token =>
                    {
                        var major = await _catalog.GetRequiredJavaMajorAsync(mc, token);
                        return await new JavaManager(AppendLog).ResolveAsync(major, JavaSourceKind.Auto, "", Report, token)
                               ?? throw new InvalidOperationException("Không có Java để cài Forge/NeoForge.");
                    }, Report, ct);
            }

            var name = string.IsNullOrWhiteSpace(info.Name) ? Path.GetFileNameWithoutExtension(path) : info.Name;
            var instance = new Instance
            {
                Name = name,
                VersionId = mc,
                RamMb = _config.DefaultRamMb,
                LoaderType = info.LoaderType,
                LoaderVersion = info.LoaderVersion,
                LaunchId = launchId
            };
            InstanceStore.Save(instance);
            var result = await new ModpackInstaller(AppendLog, _config.CurseForgeApiKey)
                .InstallAsync(path, info, instance.GameDir, Report, ct);
            var modsDir = Path.Combine(instance.GameDir, "mods");
            var modCount = Directory.Exists(modsDir) ? Directory.GetFiles(modsDir, "*", SearchOption.TopDirectoryOnly).Length : 0;
            InstanceStore.Save(instance);
            RefreshInstances(instance.Id);
            var summary = $"Đã nhập {name}: {result.Installed} file, {modCount} file trong mods/.";
            AppendLog(summary);
            foreach (var warning in result.Warnings) AppendLog("Cảnh báo: " + warning);
            SetStatus(summary + (result.Warnings.Count > 0 ? $" Có {result.Warnings.Count} cảnh báo." : ""));
        });
    }

    private async Task SearchModsAsync()
    {
        if (_selected == null) { SetStatus("Chọn instance trước khi tìm mod."); return; }
        await RunBusyAsync("Đang tìm nội dung...", async ct =>
        {
            var source = _modSourcePicker.SelectedItem?.ToString() ?? "Modrinth";
            var kind = _modKindPicker.SelectedItem?.ToString() == "ResourcePack" ? ModKind.ResourcePack : ModKind.Mod;
            var result = await _mods.SearchAsync(source, kind, (_modQuery.Text ?? "").Trim(), 1,
                _selected.VersionId, _selected.LoaderType, ct);
            _hits = result.Hits;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _modResults.Items.Clear();
                foreach (var hit in _hits)
                {
                    var warning = hit.CheckCompat(_selected.VersionId, _selected.LoaderType);
                    _modResults.Items.Add($"{hit.Title} · {hit.Subtitle}\n{hit.InfoLine}{(warning.Length > 0 ? "\n⚠ " + warning : "")}");
                }
                SetStatus($"Tìm thấy {_hits.Count} kết quả.");
            });
        });
    }

    private async Task InstallSelectedModAsync()
    {
        if (_selected == null || _modResults.SelectedIndex < 0 || _modResults.SelectedIndex >= _hits.Count)
        {
            SetStatus("Hãy chọn một mod trong danh sách.");
            return;
        }
        var hit = _hits[_modResults.SelectedIndex];
        if (hit.Kind == ModKind.Mod && string.IsNullOrWhiteSpace(_selected.LoaderType))
        {
            SetStatus("Instance chưa có mod loader. Cài Fabric/Forge trước.");
            return;
        }
        await RunBusyAsync("Đang cài nội dung...", async ct =>
        {
            var result = await _mods.InstallAsync(hit, _selected.VersionId, _selected.LoaderType,
                _selected.GameDir, Report, ct);
            SetStatus($"Đã cài {result.Installed.Count} file cho {hit.Title}.");
            foreach (var item in result.Installed) AppendLog("Đã cài: " + item);
            foreach (var warning in result.Warnings) AppendLog("Cảnh báo: " + warning);
        });
    }

    private async Task MicrosoftSignInAsync()
    {
        await RunBusyAsync("Đang mở đăng nhập Microsoft...", async _ =>
        {
            var session = await _microsoft.SignInAsync();
            _config.AuthMode = AuthMode.Microsoft;
            _config.MicrosoftName = session.Username ?? "";
            _config.Save();
            await Dispatcher.UIThread.InvokeAsync(() => _authPicker.SelectedIndex = (int)AuthMode.Microsoft);
            SetStatus("Đã đăng nhập Microsoft: " + _config.MicrosoftName);
        });
    }

    private async Task ElySignInAsync()
    {
        var user = (_elyUser.Text ?? "").Trim();
        var pass = _elyPassword.Text ?? "";
        var totp = (_elyTotp.Text ?? "").Trim();
        await RunBusyAsync("Đang đăng nhập Ely.by...", async ct =>
        {
            var acc = await _ely.LoginAsync(user, pass, totp, ct);
            _config.AuthMode = AuthMode.ElyBy;
            _config.Save();
            await Dispatcher.UIThread.InvokeAsync(() => _authPicker.SelectedIndex = (int)AuthMode.ElyBy);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _elyPassword.Text = "";
                _elyTotp.Text = "";
            });
            SetStatus("Đã đăng nhập Ely.by: " + acc.Username);
        });
    }

    private async Task ElySignOutAsync()
    {
        await RunBusyAsync("Đang đăng xuất Ely.by...", async _ =>
        {
            await _ely.LogoutAsync();
            SetStatus("Đã đăng xuất Ely.by.");
        });
    }

    private void SaveSettings()
    {
        if (!int.TryParse(_ram.Text, out var mb) || mb < 1024 || mb > 65536)
        {
            SetStatus("RAM phải từ 1024 đến 65536 MB.");
            return;
        }
        _config.DefaultRamMb = mb;
        _config.Save();
        SetStatus($"Đã lưu RAM mặc định: {mb} MB.");
    }

    private void DuplicateInstance()
    {
        if (_selected == null) return;
        var copy = InstanceStore.Duplicate(_selected);
        RefreshInstances(copy.Id);
        AppendLog("Đã nhân bản instance " + copy.Name);
    }

    private void DeleteInstance()
    {
        if (_selected == null) return;
        if (_game is { HasExited: false })
        {
            SetStatus("Hãy đóng Minecraft trước khi xóa instance.");
            return;
        }
        var name = _selected.Name;
        InstanceStore.Delete(_selected);
        _config.LastInstanceId = null;
        _config.Save();
        RefreshInstances();
        SetStatus("Đã xóa instance " + name);
    }

    private void OpenSelectedGameFolder()
    {
        if (_selected == null) return;
        Directory.CreateDirectory(_selected.GameDir);
        Platform.OpenPath(_selected.GameDir);
    }

    private void OpenSelectedModsFolder()
    {
        if (_selected == null) return;
        var dir = Path.Combine(_selected.GameDir, "mods");
        Directory.CreateDirectory(dir);
        Platform.OpenPath(dir);
    }

    private void CancelActiveTask() => _activeCts?.Cancel();

    private async Task RunBusyAsync(string initial, Func<CancellationToken, Task> work)
    {
        if (_busy) return;
        _busy = true;
        _activeCts = new CancellationTokenSource();
        Report(0, initial);
        try
        {
            await work(_activeCts.Token);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Đã hủy tác vụ.");
            AppendLog("Tác vụ đã bị hủy.");
        }
        catch (Exception ex)
        {
            AppendLog("LỖI: " + ex);
            SetStatus("Lỗi: " + ex.Message);
        }
        finally
        {
            _activeCts.Dispose();
            _activeCts = null;
            _busy = false;
            Report(100, "");
        }
    }

    private void Report(double progress, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (progress >= 0) _progress.Value = Math.Clamp(progress, 0, 100);
            if (!string.IsNullOrWhiteSpace(message)) _status.Text = message;
        });
    }

    private void SetStatus(string message) => Dispatcher.UIThread.Post(() => _status.Text = message);

    private void AppendLog(string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var current = _logs.Text ?? "";
            _logs.Text = (current + $"[{DateTime.Now:HH:mm:ss}] {message}\n");
            if (_logs.Text.Length > 120_000) _logs.Text = _logs.Text[^100_000..];
            _logs.CaretIndex = _logs.Text.Length;
        });
    }

    private static StackPanel PageStack() => new()
    {
        Margin = new Thickness(10, 18, 10, 24),
        Spacing = 14
    };

    private static Control Heading(string title, string subtitle) => new StackPanel
    {
        Spacing = 5,
        Children =
        {
            new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeight.Bold, Foreground = TextMain },
            new TextBlock { Text = subtitle, FontSize = 13, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap }
        }
    };

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeight.Bold,
        Foreground = Gold
    };

    private static Border Card(Control content) => new()
    {
        Background = Surface,
        BorderBrush = Brush.Parse("#353640"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(16),
        Padding = new Thickness(18),
        Child = content
    };

    private static Border MakePill(string text) => new()
    {
        Background = Surface2,
        BorderBrush = Brush.Parse("#4A4140"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(30),
        Padding = new Thickness(14, 8),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, Foreground = Gold, FontSize = 12, FontWeight = FontWeight.SemiBold }
    };

    private static Button MakeButton(string text, IBrush background, Action action)
    {
        var button = new Button
        {
            Content = text,
            Background = background,
            Foreground = TextMain,
            Padding = new Thickness(15, 10),
            Margin = new Thickness(0, 0, 8, 8),
            FontWeight = FontWeight.SemiBold,
            MinHeight = 38
        };
        button.Click += (_, _) => action();
        return button;
    }
}