using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Plataforma.Launcher.Services;
using Plataforma.Launcher.ViewModels;
using Plataforma.Launcher.Views;

namespace Plataforma.Launcher;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
#if DEBUG
            const string defaultApiBaseUrl = "http://localhost:5000";
#else
            const string defaultApiBaseUrl = "https://plataforma.crefeed.com.br/auth-api/";
#endif
            var apiBaseUrl = Environment.GetEnvironmentVariable("PLATAFORMA_API_BASE_URL")
                ?? defaultApiBaseUrl;
            if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var baseAddress)
                || baseAddress.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException(
                    "PLATAFORMA_API_BASE_URL must be an absolute HTTP or HTTPS URL.");
            }

            if (!string.IsNullOrEmpty(baseAddress.Query)
                || !string.IsNullOrEmpty(baseAddress.Fragment)
                || (baseAddress.Scheme == "http" && !baseAddress.IsLoopback))
            {
                throw new InvalidOperationException(
                    "PLATAFORMA_API_BASE_URL must not contain a query or fragment, and remote APIs must use HTTPS.");
            }

            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var apiBaseAddress = new Uri(
                baseAddress.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
                    ? baseAddress.AbsoluteUri
                    : baseAddress.AbsoluteUri + "/");
            PlatformLinks.Configure(apiBaseAddress);
            var tokenRefreshHandler = new TokenRefreshHandler();
            var httpClient = new HttpClient(tokenRefreshHandler) { BaseAddress = apiBaseAddress };
            var apiClient = new PlatformApiClient(httpClient);
            apiClient.AttachTo(tokenRefreshHandler);
            var downloadHttpClient = new HttpClient
            {
                Timeout = TimeSpan.FromHours(2)
            };
            var installationService = new GameInstallationService(downloadHttpClient);
            var chatRealtimeService = new FriendChatRealtimeService();
            var viewModel = new MainViewModel(
                apiClient,
                installationService,
                LauncherProtocol.FindGameLaunchUri(desktop.Args),
                new LauncherSettingsStore(),
                new LauncherUpdateService(apiBaseAddress),
                chatRealtimeService);
            viewModel.LoadRememberedEmail();
            _ = Task.Run(() => installationService.CleanupOrphanWorkingDirectories(viewModel.InstallRootPath));

            var mainWindow = new MainWindow
            {
                DataContext = viewModel
            };

            var isExplicitExit = false;

            void ShowAndActivateMainWindow()
            {
                if (!mainWindow.IsVisible)
                {
                    mainWindow.Show();
                }

                if (mainWindow.WindowState == WindowState.Minimized)
                {
                    mainWindow.WindowState = WindowState.Normal;
                }

                mainWindow.Activate();
                mainWindow.Topmost = true;
                mainWindow.Topmost = false;
            }

            TrayIcon? trayIcon = null;

            void ExitLauncherCompletely()
            {
                isExplicitExit = true;
                viewModel.PrepareForShutdown();
                if (trayIcon is not null)
                {
                    trayIcon.IsVisible = false;
                }

                desktop.Shutdown();
            }

            NativeMenu BuildTrayMenu()
            {
                var menu = new NativeMenu();

                if (viewModel.IsAuthenticated)
                {
                    if (viewModel.QuickLaunchGames.Count > 0)
                    {
                        foreach (var game in viewModel.QuickLaunchGames.Take(5))
                        {
                            var gameRef = game;
                            var gameItem = new NativeMenuItem(game.Title);
                            gameItem.Click += (_, _) => Dispatcher.UIThread.Post(() =>
                            {
                                ShowAndActivateMainWindow();
                                viewModel.SelectGameCommand.Execute(gameRef);
                                if (gameRef.IsInstalled)
                                {
                                    viewModel.PlayInstalledBuildCommand.Execute(gameRef);
                                }
                            });
                            menu.Items.Add(gameItem);
                        }

                        menu.Items.Add(new NativeMenuItemSeparator());
                    }

                    void AddSectionItem(string label, string section)
                    {
                        var item = new NativeMenuItem(label);
                        item.Click += (_, _) => Dispatcher.UIThread.Post(() =>
                        {
                            ShowAndActivateMainWindow();
                            viewModel.SetSectionCommand.Execute(section);
                        });
                        menu.Items.Add(item);
                    }

                    AddSectionItem("Loja", "Store");
                    AddSectionItem("Biblioteca", "Library");
                    AddSectionItem("Downloads", "Downloads");
                    AddSectionItem("Comunidade & Amigos", "Community");
                    AddSectionItem("Configurações", "ProfileSettings");
                    menu.Items.Add(new NativeMenuItemSeparator());
                }

                var openItem = new NativeMenuItem("Abrir ON FIRE");
                openItem.Click += (_, _) => Dispatcher.UIThread.Post(ShowAndActivateMainWindow);
                menu.Items.Add(openItem);

                var exitItem = new NativeMenuItem("Sair do ON FIRE");
                exitItem.Click += (_, _) => Dispatcher.UIThread.Post(ExitLauncherCompletely);
                menu.Items.Add(exitItem);

                return menu;
            }

            try
            {
                using var iconStream = AssetLoader.Open(new Uri("avares://Plataforma.Launcher/Assets/on-fire-logo.ico"));
                trayIcon = new TrayIcon
                {
                    Icon = new WindowIcon(iconStream),
                    ToolTipText = "ON FIRE Launcher",
                    IsVisible = true,
                    Menu = BuildTrayMenu()
                };
                trayIcon.Clicked += (_, _) => Dispatcher.UIThread.Post(ShowAndActivateMainWindow);
                TrayIcon.SetIcons(this, [trayIcon]);
            }
            catch
            {
            }

            viewModel.TrayStateInvalidated += () =>
                Dispatcher.UIThread.Post(() =>
                {
                    if (trayIcon is not null)
                    {
                        trayIcon.Menu = BuildTrayMenu();
                    }
                });

            viewModel.RequestExplicitShutdown += () =>
                isExplicitExit = true;

            viewModel.RequestMinimizeWindow += () =>
                Dispatcher.UIThread.Post(() =>
                {
                    if (mainWindow.IsVisible)
                    {
                        mainWindow.WindowState = WindowState.Minimized;
                    }
                });

            mainWindow.Opened += (_, _) =>
                _ = viewModel.RunStartupChecksAsync(CancellationToken.None);

            mainWindow.Closing += (_, e) =>
            {
                if (isExplicitExit
                    || e.CloseReason == WindowCloseReason.OSShutdown
                    || e.CloseReason == WindowCloseReason.ApplicationShutdown)
                {
                    viewModel.PrepareForShutdown();
                    if (!isExplicitExit)
                    {
                        isExplicitExit = true;
                        desktop.Shutdown();
                    }
                    return;
                }

                if (viewModel.IsAuthenticated && (viewModel.BackgroundDownloadEnabled || viewModel.HasActiveDownload))
                {
                    e.Cancel = true;
                    mainWindow.Hide();
                    return;
                }

                isExplicitExit = true;
                viewModel.PrepareForShutdown();
                if (trayIcon is not null)
                {
                    trayIcon.IsVisible = false;
                }

                desktop.Shutdown();
            };

            desktop.MainWindow = mainWindow;

            var registrationWarning = LauncherProtocol.RegisterForCurrentUser();
            if (registrationWarning is not null)
            {
                viewModel.ErrorMessage = registrationWarning;
            }

            var instanceCoordinator = new LauncherInstanceCoordinator(launchUri =>
                Dispatcher.UIThread.Post(() =>
                {
                    ShowAndActivateMainWindow();
                    if (launchUri is not null)
                    {
                        _ = viewModel.HandleLaunchUriAsync(launchUri, CancellationToken.None);
                    }
                }));

            desktop.Exit += (_, _) =>
            {
                viewModel.PrepareForShutdown();
                if (trayIcon is not null)
                {
                    trayIcon.IsVisible = false;
                    trayIcon.Dispose();
                }

                instanceCoordinator.Dispose();
                _ = Task.Run(() => chatRealtimeService.DisposeAsync().AsTask());
                httpClient.Dispose();
                downloadHttpClient.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
