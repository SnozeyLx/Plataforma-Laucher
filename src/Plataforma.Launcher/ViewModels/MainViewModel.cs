using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;
using Velopack;

namespace Plataforma.Launcher.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private static readonly JsonSerializerOptions RequirementJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly PlatformApiClient _apiClient;
    private readonly GameInstallationService _installationService;
    private readonly LauncherSettingsStore _settingsStore;
    private readonly LauncherUpdateService _updateService;
    private readonly FriendChatRealtimeService _chatRealtime;
    private string? _pendingLaunchUri;
    private UpdateInfo? _availableUpdate;
    private CancellationTokenSource? _activeDownloadCts;

    public event Action? RequestMinimizeWindow;
    public event Action? TrayStateInvalidated;
    public event Action? RequestExplicitShutdown;

    private string _loadedProfileName = string.Empty;
    private int _loadedProfileIconId = 1;
    private string _loadedProfileBio = string.Empty;
    private int _loadedBannerThemeId = 1;
    private string _loadedProfileVisibility = "Public";
    private string _loadedLibraryVisibility = "FriendsOnly";
    private string _loadedInventoryVisibility = "FriendsOnly";
    private string _loadedFriendRequestPolicy = "Everyone";
    private string _loadedPreferredLanguage = "pt-BR";

    private Guid _currentUserId;

    [ObservableProperty]
    private string email = string.Empty;

    [ObservableProperty]
    private string password = string.Empty;

    // Second login step (2FA): shown when the password is right and the account has 2FA on.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPasswordStep))]
    private bool isTwoFactorStep;

    [ObservableProperty]
    private string twoFactorCode = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TwoFactorPrompt))]
    [NotifyPropertyChangedFor(nameof(TwoFactorFieldLabel))]
    [NotifyPropertyChangedFor(nameof(TwoFactorPlaceholder))]
    [NotifyPropertyChangedFor(nameof(TwoFactorToggleText))]
    private bool useRecoveryCode;

    public bool IsPasswordStep => !IsTwoFactorStep;

    public string TwoFactorPrompt => UseRecoveryCode
        ? "Digite um dos códigos de recuperação que você guardou ao ativar a 2FA. Cada código funciona uma única vez."
        : "Abra o aplicativo autenticador no celular e digite o código de 6 dígitos da ON FIRE.";

    public string TwoFactorFieldLabel => UseRecoveryCode ? "CÓDIGO DE RECUPERAÇÃO" : "CÓDIGO DO APLICATIVO";

    public string TwoFactorPlaceholder => UseRecoveryCode ? "XXXXX-XXXXX" : "000000";

    public string TwoFactorToggleText => UseRecoveryCode
        ? "Usar o código do aplicativo"
        : "Sem acesso ao celular? Usar código de recuperação";

    [ObservableProperty]
    private bool rememberEmail = true;

    [ObservableProperty]
    private bool isAuthenticated;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string busyText = "Carregando...";

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string activeSection = "Library";

    [ObservableProperty]
    private string selectedLibraryTab = "Todos";

    [ObservableProperty]
    private string librarySearchQuery = string.Empty;

    [ObservableProperty]
    private LibraryGameViewModel? selectedGame;

    // Store & Studio state
    [ObservableProperty]
    private string storeSearchQuery = string.Empty;

    [ObservableProperty]
    private string selectedStoreCategory = "Todos";

    [ObservableProperty]
    private string selectedStorePlatform = "Todos";

    [ObservableProperty]
    private bool isGameDetailOpen;

    [ObservableProperty]
    private StoreGameViewModel? inspectedStoreGame;

    [ObservableProperty]
    private GameDetailViewModel? gameDetail;

    [ObservableProperty]
    private CheckoutViewModel? checkout;

    [ObservableProperty]
    private bool isCheckoutOpen;

    [ObservableProperty]
    private StoreGameViewModel? heroGame;

    [ObservableProperty]
    private int heroIndex;

    [ObservableProperty]
    private bool canOpenStudioDashboard;

    [ObservableProperty]
    private bool isStudioDetailOpen;

    [ObservableProperty]
    private StoreStudioDetailViewModel? currentStudioDetail;

    // Profile, Privacy & Settings
    [ObservableProperty]
    private bool isProfileModalOpen;

    [ObservableProperty]
    private string profileName = string.Empty;

    [ObservableProperty]
    private int profileIconId = 1;

    [ObservableProperty]
    private string profileBio = string.Empty;

    [ObservableProperty]
    private int bannerThemeId = 1;

    [ObservableProperty]
    private int platformLevel = 1;

    [ObservableProperty]
    private long platformExperience;

    [ObservableProperty]
    private string profileVisibility = "Public";

    [ObservableProperty]
    private string libraryVisibility = "FriendsOnly";

    [ObservableProperty]
    private string inventoryVisibility = "FriendsOnly";

    [ObservableProperty]
    private string friendRequestPolicy = "Everyone";

    [ObservableProperty]
    private string preferredLanguage = "pt-BR";

    [ObservableProperty]
    private string installRootPath = LauncherSettingsStore.DefaultInstallRootPath;

    [ObservableProperty]
    private bool launchAtStartup;

    [ObservableProperty]
    private bool backgroundDownloadEnabled = true;

    [ObservableProperty]
    private bool minimizeToTrayOnGameLaunch = true;

    [ObservableProperty]
    private string profileStatusMessage = string.Empty;

    [ObservableProperty]
    private string profileErrorMessage = string.Empty;

    [ObservableProperty]
    private string currentPassword = string.Empty;

    [ObservableProperty]
    private string newPassword = string.Empty;

    [ObservableProperty]
    private string confirmNewPassword = string.Empty;

    [ObservableProperty]
    private bool revokeOtherSessionsOnPasswordChange = true;

    [ObservableProperty]
    private string securityStatusMessage = string.Empty;

    [ObservableProperty]
    private string securityErrorMessage = string.Empty;

    // Launcher Updates
    [ObservableProperty]
    private bool isLauncherUpdateAvailable;

    [ObservableProperty]
    private bool isUpdatingLauncher;

    [ObservableProperty]
    private string launcherUpdateMessage = string.Empty;

    [ObservableProperty]
    private int launcherUpdateProgress;

    // Discord-style Startup & Login Update Gate
    [ObservableProperty]
    private bool isStartupUpdateGateVisible;

    [ObservableProperty]
    private bool isStartupReady;

    [ObservableProperty]
    private bool isStartupCheckFailed;

    [ObservableProperty]
    private string startupGateTitle = "ON FIRE Launcher";

    [ObservableProperty]
    private string startupGateStatus = "Verificando atualizações...";

    public bool IsStartupGateIndeterminate => !IsUpdatingLauncher;

    // Downloads Bar
    [ObservableProperty]
    private DownloadQueueItemViewModel? activeDownload;

    // Social, Chat & Notifications
    [ObservableProperty]
    private string activeSocialTab = "Amigos";

    [ObservableProperty]
    private string socialSearchQuery = string.Empty;

    [ObservableProperty]
    private SocialFriendViewModel? selectedChatFriend;

    [ObservableProperty]
    private string chatDraftText = string.Empty;

    [ObservableProperty]
    private bool isChatRealtimeConnected;

    [ObservableProperty]
    private string socialFeedbackMessage = string.Empty;

    [ObservableProperty]
    private bool isNotificationsDrawerOpen;

    [ObservableProperty]
    private int unreadNotificationsCount;

    [ObservableProperty]
    private bool isSocialDrawerVisible;

    [ObservableProperty]
    private string selectedSettingsSubTab = "Perfil";

    [ObservableProperty]
    private string selectedAchievementsTab = "Plataforma";

    [ObservableProperty]
    private GameAchievementGroupViewModel? selectedAchievementGame;

    public ObservableCollection<LibraryGameViewModel> Games { get; } = [];
    public ObservableCollection<LibraryGameViewModel> FilteredGames { get; } = [];
    public ObservableCollection<LibraryGameViewModel> QuickLaunchGames { get; } = [];
    public ObservableCollection<StoreGameViewModel> StoreGames { get; } = [];
    public ObservableCollection<StoreGameViewModel> FeaturedGames { get; } = [];
    public ObservableCollection<StoreGameViewModel> TopSellers { get; } = [];
    public ObservableCollection<LibraryGameViewModel> ContinuePlaying { get; } = [];
    public ObservableCollection<ToastViewModel> Toasts { get; } = [];

    public WalletViewModel Wallet { get; }

    public MarketViewModel Market { get; }

    public CommunityViewModel Community { get; }

    public bool HasTopSellers => TopSellers.Count > 0;
    public bool HasContinuePlaying => ContinuePlaying.Count > 0;
    public bool HasHeroGame => HeroGame is not null;
    public bool HasManyFeatured => FeaturedGames.Count > 1;
    public string HeroPositionText => FeaturedGames.Count == 0 ? string.Empty : $"{HeroIndex + 1} / {FeaturedGames.Count}";

    /// <summary>True while searching or filtering: the home rows give way to the results grid.</summary>
    public bool IsStoreFiltered =>
        !string.IsNullOrWhiteSpace(StoreSearchQuery)
        || SelectedStoreCategory != "Todos"
        || SelectedStorePlatform != "Todos";

    public bool ShowStoreHome => !IsStoreFiltered;
    public bool IsStoreCatalogVisible => !IsStudioDetailOpen && !IsGameDetailOpen;
    public string StoreGridTitle => IsStoreFiltered ? $"Resultados ({StoreGames.Count})" : "Todos os jogos";
    public ObservableCollection<DownloadQueueItemViewModel> DownloadQueue { get; } = [];
    public ObservableCollection<PlatformAchievementViewModel> PlatformAchievements { get; } = [];
    public ObservableCollection<GameAchievementGroupViewModel> GameAchievementGroups { get; } = [];
    public ObservableCollection<SessionDeviceViewModel> ActiveSessions { get; } = [];
    public ObservableCollection<NotificationItemViewModel> Notifications { get; } = [];
    public ObservableCollection<SocialFriendViewModel> Friends { get; } = [];
    public ObservableCollection<SocialSearchResultViewModel> SocialSearchResults { get; } = [];
    public ObservableCollection<SocialRequestViewModel> IncomingFriendRequests { get; } = [];
    public ObservableCollection<SocialRequestViewModel> OutgoingFriendRequests { get; } = [];
    public ObservableCollection<SocialBlockedViewModel> BlockedPlayers { get; } = [];
    public ObservableCollection<SocialChatMessageViewModel> ChatMessages { get; } = [];

    public IReadOnlyList<string> VisibilityOptions { get; } = ["Public", "FriendsOnly", "Private"];
    public IReadOnlyList<string> FriendPolicyOptions { get; } = ["Everyone", "Nobody"];
    public IReadOnlyList<string> LanguageOptions { get; } = ["pt-BR", "en-US", "es-ES"];
    public IReadOnlyList<string> StoreCategories { get; } = ["Todos", "Ação", "Aventura", "Estratégia", "RPG", "Corrida"];
    public IReadOnlyList<string> StorePlatforms { get; } = ["Todos", "WebGL", "Windows"];

    public string GreetingTitle => string.IsNullOrWhiteSpace(ProfileName)
        ? Email
        : ProfileName;

    public string GreetingInitial => string.IsNullOrWhiteSpace(GreetingTitle)
        ? "O"
        : GreetingTitle[..1].ToUpperInvariant();

    public string LevelBadgeText => $"Nível {PlatformLevel} · {PlatformExperience} XP";

    public string LauncherServiceStatusText => $"Serviço de Jogos: ● Conectado · {LauncherVersionLabel}";

    public string WindowTitle => $"ON FIRE Launcher {LauncherVersionLabel}";

    public string LauncherVersionLabel
    {
        get
        {
            var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
            return version is null
                ? "v1.5.2"
                : $"v{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
        }
    }

    public string TwoFactorPhaseTwoText =>
        "Autenticação em 2 etapas (2FA) via App Autenticador · Em breve na Fase 2";

    public bool IsStoreSection => ActiveSection == "Store";
    public bool IsLibrarySection => ActiveSection == "Library";
    public bool IsDownloadsSection => ActiveSection == "Downloads";
    public bool IsCommunitySection => ActiveSection == "Community";
    public bool IsWalletSection => ActiveSection == "Wallet";

    public bool IsMarketSection => ActiveSection == "Market";
    public bool IsProfileSettingsSection => ActiveSection == "ProfileSettings";
    public bool IsAchievementsSection => ActiveSection == "Achievements";

    public bool IsAchievementsTabPlatform => SelectedAchievementsTab == "Plataforma";
    public bool IsAchievementsTabGames => SelectedAchievementsTab == "Jogos";
    public bool HasGameAchievements => GameAchievementGroups.Count > 0;
    public bool HasNoGameAchievements => GameAchievementGroups.Count == 0;
    public bool HasSelectedAchievementGame => SelectedAchievementGame is not null;

    public int PlatformAchievementsUnlocked => PlatformAchievements.Count(a => a.IsCompleted);
    public double PlatformAchievementsPercent => PlatformAchievements.Count == 0
        ? 0
        : PlatformAchievementsUnlocked * 100.0 / PlatformAchievements.Count;
    public string PlatformAchievementsSummary =>
        $"Você desbloqueou {PlatformAchievementsUnlocked} de {PlatformAchievements.Count} ({Math.Round(PlatformAchievementsPercent)}%) · " +
        $"{PlatformAchievements.Where(a => a.IsCompleted).Sum(a => a.Points)} XP";
    public string GamesAchievementsTabLabel => $"Conquistas dos Jogos ({GameAchievementGroups.Count})";

    public bool IsLibraryTabAll => SelectedLibraryTab == "Todos";
    public bool IsLibraryTabInstalled => SelectedLibraryTab == "Instalados";
    public bool IsLibraryTabDownloads => SelectedLibraryTab == "Downloads";
    public bool IsLibraryTabFavorites => SelectedLibraryTab == "Favoritos";

    public bool IsSocialTabFriends => ActiveSocialTab == "Amigos";
    public bool IsSocialTabSearch => ActiveSocialTab == "Buscar";
    public bool IsSocialTabRequests => ActiveSocialTab == "Pedidos";
    public bool IsSocialTabBlocked => ActiveSocialTab == "Bloqueados";

    public bool IsSettingsTabProfile => SelectedSettingsSubTab == "Perfil";
    public bool IsSettingsTabSecurity => SelectedSettingsSubTab == "Segurança";
    public bool IsSettingsTabDesktop => SelectedSettingsSubTab == "Desktop";
    public bool IsSettingsTabAchievements => SelectedSettingsSubTab == "Conquistas";

    public bool HasSelectedGame => SelectedGame is not null;
    public bool HasFilteredGames => FilteredGames.Count > 0;
    public bool HasNoFilteredGames => FilteredGames.Count == 0;
    public bool HasQuickLaunchGames => QuickLaunchGames.Count > 0;
    public bool HasActiveDownload => ActiveDownload is not null && ActiveDownload.IsActive;
    public bool HasNoDownloads => DownloadQueue.Count == 0;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool HasProfileError => !string.IsNullOrWhiteSpace(ProfileErrorMessage);
    public bool HasProfileStatus => !string.IsNullOrWhiteSpace(ProfileStatusMessage);
    public bool HasSecurityError => !string.IsNullOrWhiteSpace(SecurityErrorMessage);
    public bool HasSecurityStatus => !string.IsNullOrWhiteSpace(SecurityStatusMessage);
    public bool HasUnreadNotifications => UnreadNotificationsCount > 0;
    public bool HasSelectedChatFriend => SelectedChatFriend is not null;
    public string ChatCharacterCounter => $"{ChatDraftText.Length}/2000";

    public string CurrentChatHeader => SelectedChatFriend is null
        ? "Selecione um amigo para conversar"
        : $"{SelectedChatFriend.PlayerName} · {SelectedChatFriend.PresenceText}";

    public string SelectedProfileAvatarHex => LauncherAvatarCatalog.GetAccentHex(ProfileIconId);
    public Bitmap? SelectedProfileAvatarBitmap => LauncherAvatarCatalog.GetBitmap(ProfileIconId);
    public string SelectedProfileAvatarName => LauncherAvatarCatalog.GetEntry(ProfileIconId).Name;
    public string SelectedBannerColorHex => GetBannerAccentHex(BannerThemeId);

    public IReadOnlyList<LauncherAvatarOptionViewModel> AvatarOptions { get; } =
        LauncherAvatarCatalog.Entries
            .Select(entry => new LauncherAvatarOptionViewModel(entry, entry.Id == 1))
            .ToArray();

    public MainViewModel(
        PlatformApiClient apiClient,
        GameInstallationService installationService,
        string? initialLaunchUri,
        LauncherSettingsStore settingsStore,
        LauncherUpdateService updateService,
        FriendChatRealtimeService chatRealtime)
    {
        _apiClient = apiClient;
        _installationService = installationService;
        _pendingLaunchUri = initialLaunchUri;
        _settingsStore = settingsStore;
        _updateService = updateService;
        _chatRealtime = chatRealtime;

        _chatRealtime.MessageReceived += HandleRealtimeMessageReceived;
        _chatRealtime.UnreadNotificationReceived += HandleRealtimeUnreadNotification;
        _chatRealtime.ConnectionStateChanged += connected =>
            Dispatcher.UIThread.Post(() => IsChatRealtimeConnected = connected);

        Wallet = new WalletViewModel(apiClient);
        Market = new MarketViewModel(apiClient, Wallet, PushToast);
        Community = new CommunityViewModel(apiClient);
        HookFriendsPanel();
        _heroTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _heroTimer.Tick += (_, _) => MoveHero(1);

        SeedStorePlaceholders();
    }

    private readonly DispatcherTimer _heroTimer;

    public void LoadRememberedEmail()
    {
        var settings = _settingsStore.Load();
        if (!string.IsNullOrWhiteSpace(settings.RememberedEmail))
        {
            Email = settings.RememberedEmail;
            RememberEmail = true;
        }

        InstallRootPath = settings.InstallRootPath;
        LaunchAtStartup = settings.LaunchAtStartup;
        BackgroundDownloadEnabled = settings.BackgroundDownloadEnabled;
        MinimizeToTrayOnGameLaunch = settings.MinimizeToTrayOnGameLaunch;
        PreferredLanguage = settings.PreferredLanguage;
    }

    public void PersistLauncherSettings()
    {
        _settingsStore.Save(new LauncherSettings(
            RememberedEmail: RememberEmail ? Email.Trim() : string.Empty,
            InstallRootPath: string.IsNullOrWhiteSpace(InstallRootPath)
                ? LauncherSettingsStore.DefaultInstallRootPath
                : InstallRootPath.Trim(),
            LaunchAtStartup: LaunchAtStartup,
            BackgroundDownloadEnabled: BackgroundDownloadEnabled,
            MinimizeToTrayOnGameLaunch: MinimizeToTrayOnGameLaunch,
            PreferredLanguage: PreferredLanguage));
    }

    public void SetInstallRootPath(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return;
        }

        InstallRootPath = folderPath.Trim();
        PersistLauncherSettings();
        RefreshInstalledStatesForAllGames();
        StatusMessage = $"Pasta de instalação atualizada: {InstallRootPath}";
    }

    public void AttachManualExecutable(string executablePath)
    {
        if (SelectedGame is null || string.IsNullOrWhiteSpace(executablePath))
        {
            return;
        }

        if (!SelectedGame.ExecutableCandidates.Contains(executablePath, StringComparer.OrdinalIgnoreCase))
        {
            SelectedGame.ExecutableCandidates.Insert(0, executablePath);
        }

        SelectedGame.SelectedExecutablePath = executablePath;
        SelectedGame.IsInstalled = true;
        SelectedGame.IsExecutableSelectionRequired = false;
        SelectedGame.Status = "Pronto para jogar";
        SelectedGame.InstalledVersion = "Local (.exe)";
        ApplyLibraryFilters();
        StatusMessage = $"Executável vinculado a {SelectedGame.Title}.";
    }

    [RelayCommand]
    private void SetSection(string section)
    {
        if (string.IsNullOrWhiteSpace(section))
        {
            return;
        }

        ActiveSection = section;
        IsStudioDetailOpen = false;
        IsGameDetailOpen = false;
        GameDetail = null;
        ErrorMessage = string.Empty;
        if (section == "Wallet" && IsAuthenticated)
        {
            _ = Wallet.RefreshAsync();
        }

        if (section == "Market" && IsAuthenticated)
        {
            _ = Market.RefreshAsync();
        }

        if (section == "Community")
        {
            _ = Community.RefreshIfStaleAsync();
        }

        if (section == "Achievements" && IsAuthenticated)
        {
            _ = LoadPlatformAchievementsAsync();
            _ = LoadGameAchievementsAsync();
        }
    }

    [RelayCommand]
    private void SetAchievementsTab(string tab)
    {
        if (string.IsNullOrWhiteSpace(tab))
        {
            return;
        }

        SelectedAchievementsTab = tab;
    }

    [RelayCommand]
    private void SetLibraryTab(string tab)
    {
        if (string.IsNullOrWhiteSpace(tab))
        {
            return;
        }

        SelectedLibraryTab = tab;
        ApplyLibraryFilters();
    }

    [RelayCommand]
    private void SetSocialTab(string tab)
    {
        if (string.IsNullOrWhiteSpace(tab))
        {
            return;
        }

        ActiveSocialTab = tab;
        SocialFeedbackMessage = string.Empty;
    }

    [RelayCommand]
    private void SetSettingsSubTab(string tab)
    {
        if (string.IsNullOrWhiteSpace(tab))
        {
            return;
        }

        SelectedSettingsSubTab = tab;
        if (tab == "Segurança" && IsAuthenticated)
        {
            _ = LoadSessionsAsync();
        }
        else if (tab == "Conquistas" && IsAuthenticated)
        {
            _ = LoadPlatformAchievementsAsync();
        }
    }

    [RelayCommand]
    private void ToggleSocialDrawer()
    {
        IsSocialDrawerVisible = !IsSocialDrawerVisible;
    }

    [RelayCommand]
    private void ToggleNotificationsDrawer()
    {
        IsNotificationsDrawerOpen = !IsNotificationsDrawerOpen;
    }

    /// <summary>Esc closes panels opened just to look (notifications, checkout); never the update gate or chat.</summary>
    public bool DismissLightOverlay()
    {
        if (HasFriendsDialog)
        {
            CloseFriendsDialog();
            return true;
        }

        if (IsNotificationsDrawerOpen)
        {
            IsNotificationsDrawerOpen = false;
            return true;
        }

        if (IsCheckoutOpen && Checkout is { IsSubmitting: false })
        {
            CloseCheckout();
            return true;
        }

        return false;
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        if (!IsStartupReady)
        {
            ErrorMessage = "Verifique a conexão e as atualizações antes de entrar.";
            return;
        }

        if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Informe seu e-mail e senha para entrar.";
            return;
        }

        IsBusy = true;
        IsStartupUpdateGateVisible = true;
        StartupGateTitle = "ON FIRE Launcher";
        StartupGateStatus = "Autenticando na ON FIRE...";

        try
        {
            var needsCode = await _apiClient.LoginAsync(Email, Password, CancellationToken.None);
            Password = string.Empty;
            PersistLauncherSettings();
            if (needsCode)
            {
                TwoFactorCode = string.Empty;
                UseRecoveryCode = false;
                IsTwoFactorStep = true;
                return;
            }

            await FinishLoginAsync();
        }
        catch (Exception exception)
        {
            IsAuthenticated = false;
            ErrorMessage = MapFriendlyError(exception, "Não foi possível entrar.");
        }
        finally
        {
            IsBusy = false;
            IsStartupUpdateGateVisible = false;
        }
    }

    [RelayCommand]
    private async Task SubmitTwoFactorAsync()
    {
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        if (string.IsNullOrWhiteSpace(TwoFactorCode))
        {
            ErrorMessage = UseRecoveryCode ? "Digite um código de recuperação." : "Digite o código de 6 dígitos do aplicativo.";
            return;
        }

        IsBusy = true;
        IsStartupUpdateGateVisible = true;
        StartupGateTitle = "ON FIRE Launcher";
        StartupGateStatus = "Verificando o código...";
        try
        {
            await _apiClient.CompleteTwoFactorLoginAsync(
                UseRecoveryCode ? null : TwoFactorCode,
                UseRecoveryCode ? TwoFactorCode : null,
                CancellationToken.None);
            IsTwoFactorStep = false;
            TwoFactorCode = string.Empty;
            await FinishLoginAsync();
        }
        catch (Exception exception)
        {
            IsAuthenticated = false;
            ErrorMessage = MapFriendlyError(exception, "Código inválido.");
            TwoFactorCode = string.Empty;
            // Expired challenge (5 min) or password changed: back to e-mail and password.
            if (ErrorMessage.StartsWith("A verificação expirou", StringComparison.Ordinal))
            {
                IsTwoFactorStep = false;
            }
        }
        finally
        {
            IsBusy = false;
            IsStartupUpdateGateVisible = false;
        }
    }

    [RelayCommand]
    private void ToggleRecoveryCode()
    {
        UseRecoveryCode = !UseRecoveryCode;
        TwoFactorCode = string.Empty;
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private void CancelTwoFactor()
    {
        _apiClient.CancelTwoFactorLogin();
        IsTwoFactorStep = false;
        TwoFactorCode = string.Empty;
        ErrorMessage = string.Empty;
    }

    private async Task FinishLoginAsync()
    {
        StartupGateStatus = "Sincronizando biblioteca, loja e amigos...";
        await LoadAuthenticatedStateAsync(CancellationToken.None);
        IsAuthenticated = true;

        if (!string.IsNullOrWhiteSpace(_pendingLaunchUri))
        {
            var uri = _pendingLaunchUri;
            _pendingLaunchUri = null;
            IsStartupUpdateGateVisible = false;
            await HandleLaunchUriAsync(uri, CancellationToken.None);
        }
    }

    [RelayCommand]
    private async Task ForgotPasswordAsync()
    {
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(Email))
        {
            ErrorMessage = "Digite seu e-mail acima para receber o link de recuperação.";
            return;
        }

        IsBusy = true;
        BusyText = "Enviando e-mail de recuperação...";

        try
        {
            StatusMessage = await _apiClient.ForgotPasswordAsync(Email, CancellationToken.None);
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, "Não foi possível enviar a recuperação.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        _activeDownloadCts?.Cancel();
        await _chatRealtime.DisconnectAsync();
        await _apiClient.LogoutAsync(CancellationToken.None);

        IsAuthenticated = false;
        IsProfileModalOpen = false;
        IsStudioDetailOpen = false;
        IsGameDetailOpen = false;
        IsNotificationsDrawerOpen = false;
        CloseCheckout();
        GameDetail = null;
        Wallet.Clear();
        Market.Clear();
        CanOpenStudioDashboard = false;
        Toasts.Clear();
        ContinuePlaying.Clear();
        OnPropertyChanged(nameof(HasContinuePlaying));
        Games.Clear();
        FilteredGames.Clear();
        QuickLaunchGames.Clear();
        Friends.Clear();
        ChatMessages.Clear();
        Notifications.Clear();
        ActiveSessions.Clear();
        SelectedGame = null;
        SelectedChatFriend = null;
        UnreadNotificationsCount = 0;
        ProfileName = string.Empty;
        StatusMessage = "Sessão encerrada.";
    }

    [RelayCommand]
    private async Task RefreshAllAsync()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        IsBusy = true;
        BusyText = "Sincronizando catálogo, biblioteca e social...";

        try
        {
            await LoadAuthenticatedStateAsync(CancellationToken.None);
            StatusMessage = "Plataforma sincronizada.";
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, "Não foi possível atualizar os dados.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LoadStoreGamesAsync()
    {
        ErrorMessage = string.Empty;
        try
        {
            var catalog = await _apiClient.GetStoreGamesAsync(
                StoreSearchQuery,
                SelectedStoreCategory,
                SelectedStorePlatform,
                CancellationToken.None);

            StoreGames.Clear();
            foreach (var card in catalog)
            {
                StoreGames.Add(MapStoreGameCard(card));
            }

            if (StoreGames.Count == 0 && string.IsNullOrWhiteSpace(StoreSearchQuery))
            {
                SeedStorePlaceholders();
            }
        }
        catch
        {
            if (StoreGames.Count == 0)
            {
                SeedStorePlaceholders();
            }
        }

        if (!IsStoreFiltered)
        {
            RebuildFeatured();
        }

        RaiseStoreHomeState();
    }

    private async Task LoadTopSellersAsync()
    {
        try
        {
            var cards = await _apiClient.GetTopSellersAsync(30, 8, CancellationToken.None);
            TopSellers.Clear();
            foreach (var card in cards)
            {
                TopSellers.Add(MapStoreGameCard(card));
            }
        }
        catch
        {
            TopSellers.Clear();
        }

        OnPropertyChanged(nameof(HasTopSellers));
    }

    private void RebuildFeatured()
    {
        var featured = StoreGames.Where(game => game.IsFeatured).ToList();
        if (featured.Count == 0)
        {
            featured = StoreGames.Take(5).ToList();
        }

        FeaturedGames.Clear();
        foreach (var game in featured)
        {
            FeaturedGames.Add(game);
        }

        HeroIndex = 0;
        HeroGame = FeaturedGames.FirstOrDefault();
        if (FeaturedGames.Count > 1)
        {
            _heroTimer.Stop();
            _heroTimer.Start();
        }
        else
        {
            _heroTimer.Stop();
        }

        OnPropertyChanged(nameof(HasManyFeatured));
        OnPropertyChanged(nameof(HeroPositionText));
    }

    private void MoveHero(int delta)
    {
        if (FeaturedGames.Count == 0)
        {
            return;
        }

        HeroIndex = ((HeroIndex + delta) % FeaturedGames.Count + FeaturedGames.Count) % FeaturedGames.Count;
        HeroGame = FeaturedGames[HeroIndex];
        OnPropertyChanged(nameof(HeroPositionText));
    }

    [RelayCommand]
    private void NextHero()
    {
        MoveHero(1);
        _heroTimer.Stop();
        _heroTimer.Start();
    }

    [RelayCommand]
    private void PreviousHero()
    {
        MoveHero(-1);
        _heroTimer.Stop();
        _heroTimer.Start();
    }

    [RelayCommand]
    private async Task ClearStoreFiltersAsync()
    {
        StoreSearchQuery = string.Empty;
        SelectedStoreCategory = "Todos";
        SelectedStorePlatform = "Todos";
        await LoadStoreGamesAsync();
    }

    private void RaiseStoreHomeState()
    {
        OnPropertyChanged(nameof(IsStoreFiltered));
        OnPropertyChanged(nameof(ShowStoreHome));
        OnPropertyChanged(nameof(StoreGridTitle));
    }

    [RelayCommand]
    private async Task SetStoreCategoryAsync(string category)
    {
        SelectedStoreCategory = string.IsNullOrWhiteSpace(category) ? "Todos" : category;
        await LoadStoreGamesAsync();
    }

    [RelayCommand]
    private async Task SetStorePlatformAsync(string platform)
    {
        SelectedStorePlatform = string.IsNullOrWhiteSpace(platform) ? "Todos" : platform;
        await LoadStoreGamesAsync();
    }

    [RelayCommand]
    private async Task OpenStoreGameDetailAsync(StoreGameViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        await OpenGamePageAsync(card.Slug, card);
    }

    /// <summary>Opens a game's store page by slug (used from the library and from notifications).</summary>
    [RelayCommand]
    private Task OpenGamePageBySlugAsync(string? slug) =>
        string.IsNullOrWhiteSpace(slug) ? Task.CompletedTask : OpenGamePageAsync(slug, null);

    private async Task OpenGamePageAsync(string slug, StoreGameViewModel? card)
    {
        var placeholder = card ?? StoreGames.FirstOrDefault(game => string.Equals(game.Slug, slug, StringComparison.OrdinalIgnoreCase))
            ?? new StoreGameViewModel { Slug = slug, Title = Games.FirstOrDefault(g => g.Slug == slug)?.Title ?? slug };

        ActiveSection = "Store";
        IsStudioDetailOpen = false;
        InspectedStoreGame = placeholder;
        GameDetail = new GameDetailViewModel(_apiClient, placeholder, IsAuthenticated, PushToast);
        IsGameDetailOpen = true;

        StoreGameDetailResponse? detail = null;
        try
        {
            detail = await _apiClient.GetStoreGameDetailAsync(slug, CancellationToken.None);
            var mapped = MapStoreGameDetail(detail, placeholder);
            if (!string.Equals(InspectedStoreGame?.Slug, slug, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            InspectedStoreGame = mapped;
            GameDetail = new GameDetailViewModel(_apiClient, mapped, IsAuthenticated, PushToast);
        }
        catch (Exception exception)
        {
            PushToast("Página do jogo indisponível", MapFriendlyError(exception, "Tente novamente em instantes."), "error");
        }

        if (GameDetail is { } page && string.Equals(page.Game.Slug, slug, StringComparison.OrdinalIgnoreCase))
        {
            await page.LoadAsync(detail);
        }
    }

    [RelayCommand]
    private void CloseGameDetail()
    {
        IsGameDetailOpen = false;
        GameDetail = null;
    }

    /// <summary>The library entry of the game on the open store page, when the player owns it.</summary>
    public LibraryGameViewModel? FindLibraryGame(string slug) =>
        Games.FirstOrDefault(game => string.Equals(game.Slug, slug, StringComparison.OrdinalIgnoreCase));

    [RelayCommand]
    private void OpenInLibrary(string? slug)
    {
        var game = string.IsNullOrWhiteSpace(slug) ? null : FindLibraryGame(slug);
        IsGameDetailOpen = false;
        GameDetail = null;
        ActiveSection = "Library";
        if (game is not null)
        {
            SelectGame(game);
        }
    }

    [RelayCommand]
    private async Task OpenCheckoutAsync(StoreGameViewModel? game)
    {
        if (game is null || !IsAuthenticated)
        {
            return;
        }

        CloseCheckout();
        var checkoutVm = new CheckoutViewModel(_apiClient, game, OnCheckoutPurchasedAsync);
        checkoutVm.CloseRequested += CloseCheckout;
        checkoutVm.OpenLibraryRequested += slug =>
        {
            CloseCheckout();
            OpenInLibrary(slug);
        };
        Checkout = checkoutVm;
        IsCheckoutOpen = true;
        await checkoutVm.LoadAsync();
    }

    [RelayCommand]
    private void CloseCheckout()
    {
        IsCheckoutOpen = false;
        if (Checkout is { } current)
        {
            current.CloseRequested -= CloseCheckout;
        }

        Checkout = null;
    }

    private async Task OnCheckoutPurchasedAsync(StoreCheckoutResultResponse result)
    {
        foreach (var slug in result.AcquiredSlugs)
        {
            foreach (var game in StoreGames.Concat(TopSellers).Concat(FeaturedGames)
                         .Append(InspectedStoreGame)
                         .Where(game => game is not null && string.Equals(game.Slug, slug, StringComparison.OrdinalIgnoreCase)))
            {
                game!.IsPurchased = true;
                game.IsWishlisted = false;
            }
        }

        PushToast("Compra concluída!", result.Message, "success");
        await Task.WhenAll(
            LoadLibraryAsync(CancellationToken.None),
            LoadNotificationsAsync(CancellationToken.None),
            Wallet.RefreshAsync());
        if (GameDetail is { } page)
        {
            await page.LoadAsync(null);
        }
    }

    [RelayCommand]
    private void OpenStudioDashboard() => OpenExternalHttpsUrl(PlatformLinks.StudioDashboard);

    [RelayCommand]
    private void OpenWalletWeb() => OpenExternalHttpsUrl(PlatformLinks.Wallet);

    /// <summary>Opens the web wallet with the top-up dialog: the launcher never takes payments itself.</summary>
    [RelayCommand]
    private void OpenWalletDeposit() => OpenExternalHttpsUrl(PlatformLinks.WalletDeposit);

    /// <summary>Opens a web wallet tab (mercado, inventario, extrato, saques) for what the launcher does not do.</summary>
    [RelayCommand]
    private void OpenWalletWebTab(string? tab) => OpenExternalHttpsUrl(PlatformLinks.WalletTab(string.IsNullOrWhiteSpace(tab) ? "mercado" : tab));

    /// <summary>The player came back to the launcher (maybe from topping up on the web): refresh what shows money.</summary>
    public void OnWindowActivated()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        _ = Wallet.RefreshIfStaleAsync();
        if (IsMarketSection)
        {
            _ = Market.RefreshIfStaleAsync();
        }

        if (Checkout is { } checkout && IsCheckoutOpen)
        {
            _ = checkout.LoadAsync();
        }
    }

    [RelayCommand]
    private void DismissToast(ToastViewModel? toast)
    {
        if (toast is not null)
        {
            Toasts.Remove(toast);
        }
    }

    /// <summary>Shows a toast in the top-right corner for a few seconds (tone: success, error or info).</summary>
    public void PushToast(string title, string body, string tone)
    {
        void Show()
        {
            var toast = new ToastViewModel(title, body, tone);
            Toasts.Add(toast);
            while (Toasts.Count > 4)
            {
                Toasts.RemoveAt(0);
            }

            DispatcherTimer.RunOnce(() => Toasts.Remove(toast), TimeSpan.FromSeconds(tone == "error" ? 7 : 4.5));
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Show();
        }
        else
        {
            Dispatcher.UIThread.Post(Show);
        }
    }

    [RelayCommand]
    private async Task AcquireFreeGameAsync(StoreGameViewModel? game)
    {
        if (game is null || !IsAuthenticated)
        {
            return;
        }

        IsBusy = true;
        BusyText = $"Adquirindo {game.Title} gratuitamente...";

        try
        {
            var result = await _apiClient.CheckoutGamesAsync([game.Slug], "free", CancellationToken.None);
            game.IsPurchased = true;
            game.IsWishlisted = false;
            await Task.WhenAll(
                LoadLibraryAsync(CancellationToken.None),
                LoadStoreGamesAsync(),
                LoadNotificationsAsync(CancellationToken.None));
            await Wallet.RefreshAsync();
            if (InspectedStoreGame is { } inspected && inspected.Slug == game.Slug)
            {
                inspected.IsPurchased = true;
            }

            PushToast("Jogo adicionado à biblioteca", result.Message, "success");
            if (GameDetail is { } page && page.Game.Slug == game.Slug)
            {
                await page.LoadAsync(null);
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, $"Não foi possível adquirir {game.Title}.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenStudioAsync(string? studioSlug)
    {
        if (string.IsNullOrWhiteSpace(studioSlug))
        {
            return;
        }

        IsBusy = true;
        BusyText = "Abrindo página da produtora...";

        try
        {
            var studio = await _apiClient.GetStudioDetailAsync(studioSlug, CancellationToken.None);
            var detailVm = new StoreStudioDetailViewModel
            {
                Name = studio.Name,
                Slug = studio.Slug,
                Description = studio.Description ?? "Produtora oficial publicada na ON FIRE.",
                WebsiteUrl = studio.WebsiteUrl ?? string.Empty,
                IsVerified = studio.IsVerified,
                FollowerCount = studio.FollowerCount,
                IsFollowing = studio.IsFollowing
            };

            foreach (var game in studio.Games)
            {
                detailVm.Games.Add(MapStoreGameCard(game));
            }

            CurrentStudioDetail = detailVm;
            IsGameDetailOpen = false;
            IsStudioDetailOpen = true;
            ActiveSection = "Store";
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, "Não foi possível carregar a página da produtora.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CloseStudio()
    {
        IsStudioDetailOpen = false;
    }

    [RelayCommand]
    private async Task ToggleFollowStudioAsync()
    {
        if (CurrentStudioDetail is null || !IsAuthenticated)
        {
            return;
        }

        try
        {
            if (CurrentStudioDetail.IsFollowing)
            {
                await _apiClient.UnfollowStudioAsync(CurrentStudioDetail.Slug, CancellationToken.None);
                CurrentStudioDetail.IsFollowing = false;
                CurrentStudioDetail.FollowerCount = Math.Max(0, CurrentStudioDetail.FollowerCount - 1);
            }
            else
            {
                await _apiClient.FollowStudioAsync(CurrentStudioDetail.Slug, CancellationToken.None);
                CurrentStudioDetail.IsFollowing = true;
                CurrentStudioDetail.FollowerCount += 1;
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, "Não foi possível atualizar o acompanhamento da produtora.");
        }
    }

    [RelayCommand]
    private async Task ToggleWishlistAsync(StoreGameViewModel? game)
    {
        if (game is null || !IsAuthenticated)
        {
            return;
        }

        try
        {
            if (game.IsWishlisted)
            {
                await _apiClient.RemoveWishlistAsync(game.Slug, CancellationToken.None);
                game.IsWishlisted = false;
                StatusMessage = $"{game.Title} removido da Lista de Desejos.";
            }
            else
            {
                await _apiClient.AddWishlistAsync(game.Slug, CancellationToken.None);
                game.IsWishlisted = true;
                StatusMessage = $"{game.Title} adicionado à Lista de Desejos.";
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, "Não foi possível atualizar a Lista de Desejos.");
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(LibraryGameViewModel? game)
    {
        if (game is null || !IsAuthenticated)
        {
            return;
        }

        var nextState = !game.IsFavorite;
        try
        {
            await _apiClient.SetLibraryFavoriteAsync(game.Slug, nextState, CancellationToken.None);
            game.IsFavorite = nextState;
            ApplyLibraryFilters();
            StatusMessage = nextState
                ? $"{game.Title} marcado como favorito."
                : $"{game.Title} removido dos favoritos.";
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, "Não foi possível salvar favorito.");
        }
    }

    [RelayCommand]
    private void SelectGame(LibraryGameViewModel? game)
    {
        if (game is null)
        {
            return;
        }

        SelectedGame = game;
        IsStudioDetailOpen = false;
        ActiveSection = "Library";
    }

    [RelayCommand]
    private async Task DownloadWindowsBuildAsync(LibraryGameViewModel? targetGame)
    {
        var game = targetGame ?? SelectedGame;
        if (game is null)
        {
            return;
        }

        if (!game.CanDownloadWindows)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        _activeDownloadCts?.Cancel();
        _activeDownloadCts?.Dispose();
        _activeDownloadCts = new CancellationTokenSource();
        var cancellationToken = _activeDownloadCts.Token;

        var queueItem = DownloadQueue.FirstOrDefault(item =>
            string.Equals(item.Slug, game.Slug, StringComparison.OrdinalIgnoreCase));
        if (queueItem is null)
        {
            queueItem = new DownloadQueueItemViewModel
            {
                Slug = game.Slug,
                Title = game.Title
            };
            DownloadQueue.Insert(0, queueItem);
        }

        queueItem.IsCancelled = false;
        queueItem.IsCompleted = false;
        queueItem.IsActive = true;
        queueItem.Percent = 0;
        queueItem.PercentLabel = "0%";
        queueItem.StatusLabel = "Preparando download...";
        queueItem.SizeSummary = "Iniciando...";
        queueItem.RemainingSummary = string.Empty;
        queueItem.EtaLabel = string.Empty;

        ActiveDownload = queueItem;
        OnPropertyChanged(nameof(HasActiveDownload));
        OnPropertyChanged(nameof(HasNoDownloads));

        game.IsDownloading = true;
        game.DownloadPercent = 0;
        game.Status = "Baixando...";
        ApplyLibraryFilters();

        try
        {
            var access = await _apiClient.GetBuildAccessAsync(game.Slug, "windows", cancellationToken);
            if (!Uri.TryCreate(access.Url, UriKind.Absolute, out var archiveUri)
                || archiveUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("O servidor não retornou um link seguro para baixar este jogo.");
            }

            var progress = new Progress<GameDownloadProgress>(update =>
            {
                game.DownloadPercent = update.Percent;
                queueItem.Percent = update.Percent;
                queueItem.PercentLabel = $"{Math.Round(update.Percent):0}%";
                queueItem.StatusLabel = update.PhaseText;

                if (update.TotalBytes is > 0)
                {
                    var totalMb = update.TotalBytes.Value / (1024.0 * 1024.0);
                    var downloadedMb = update.BytesDownloaded / (1024.0 * 1024.0);
                    var remainingMb = Math.Max(0, totalMb - downloadedMb);

                    queueItem.SizeSummary = FormatSizePair(downloadedMb, totalMb);
                    queueItem.RemainingSummary = $"Falta {FormatSingleSize(remainingMb)}";
                    game.DownloadProgressText = $"{queueItem.PercentLabel} · {queueItem.SizeSummary}";
                }
                else
                {
                    queueItem.SizeSummary = update.PhaseText;
                    queueItem.RemainingSummary = string.Empty;
                    game.DownloadProgressText = $"{queueItem.PercentLabel} · {update.PhaseText}";
                }

                queueItem.EtaLabel = update.EstimatedRemaining is { TotalSeconds: >= 1 } eta
                    ? FormatEta(eta)
                    : string.Empty;
            });

            var executables = await _installationService.DownloadAndInstallAsync(
                archiveUri,
                game.Slug,
                InstallRootPath,
                progress,
                cancellationToken);

            game.IsUpdateAvailable = false;
            ApplyInstalledExecutables(game, executables);
            queueItem.IsActive = false;
            queueItem.IsCompleted = true;
            queueItem.Percent = 100;
            queueItem.PercentLabel = "100%";
            queueItem.StatusLabel = "Instalado e pronto";
            queueItem.RemainingSummary = string.Empty;
            queueItem.EtaLabel = string.Empty;
            StatusMessage = $"{game.Title} instalado com sucesso.";
        }
        catch (OperationCanceledException)
        {
            queueItem.IsActive = false;
            queueItem.IsCancelled = true;
            queueItem.StatusLabel = "Download cancelado";
            queueItem.EtaLabel = string.Empty;
            game.Status = !game.IsInstalled ? "Na biblioteca" : game.IsUpdateAvailable ? "Atualização disponível" : "Pronto para jogar";
            StatusMessage = $"Download de {game.Title} cancelado.";
        }
        catch (Exception exception)
        {
            queueItem.IsActive = false;
            queueItem.StatusLabel = "Falha no download";
            queueItem.EtaLabel = string.Empty;
            ErrorMessage = MapFriendlyError(exception, $"Não foi possível baixar {game.Title}.");
            game.Status = !game.IsInstalled ? "Na biblioteca" : game.IsUpdateAvailable ? "Atualização disponível" : "Pronto para jogar";
        }
        finally
        {
            game.IsDownloading = false;
            game.DownloadProgressText = string.Empty;
            OnPropertyChanged(nameof(HasActiveDownload));
            ApplyLibraryFilters();
        }
    }

    [RelayCommand]
    private void CancelActiveDownload()
    {
        _activeDownloadCts?.Cancel();
    }

    [RelayCommand]
    private void DismissError()
    {
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private void DismissStatus()
    {
        StatusMessage = string.Empty;
    }

    public void PrepareForShutdown()
    {
        try
        {
            _activeDownloadCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _ = Task.Run(() => _chatRealtime.DisconnectAsync());
    }

    [RelayCommand]
    private void SelectExecutable(string executablePath)
    {
        if (SelectedGame is null || string.IsNullOrWhiteSpace(executablePath))
        {
            return;
        }

        SelectedGame.SelectedExecutablePath = executablePath;
        SelectedGame.IsExecutableSelectionRequired = false;
        SelectedGame.Status = "Pronto para jogar";
    }

    [RelayCommand]
    private async Task PlayPrimaryActionAsync(LibraryGameViewModel? targetGame)
    {
        var game = targetGame ?? SelectedGame;
        if (game is null)
        {
            return;
        }

        if (game.IsInstalled)
        {
            await PlayInstalledBuildAsync(game);
            return;
        }

        if (game.CanDownloadWindows)
        {
            await DownloadWindowsBuildAsync(game);
            return;
        }

        if (game.CanPlayWebGl)
        {
            await PlayWebGlBuildAsync(game);
        }
    }

    [RelayCommand]
    private async Task PlayInstalledBuildAsync(LibraryGameViewModel? targetGame)
    {
        var game = targetGame ?? SelectedGame;
        if (game is null || game.IsDownloading)
        {
            return;
        }

        ErrorMessage = string.Empty;

        // An outdated copy never launches: update first, then play only if the update went through.
        if (game.IsWindowsBuildAvailable)
        {
            await RefreshUpdateStateAsync(game, CancellationToken.None);
            if (game.IsUpdateAvailable)
            {
                StatusMessage = $"Atualizando {game.Title} antes de jogar...";
                await DownloadWindowsBuildAsync(game);
                if (game.IsUpdateAvailable)
                {
                    ErrorMessage = string.IsNullOrWhiteSpace(ErrorMessage)
                        ? $"{game.Title} precisa ser atualizado antes de jogar."
                        : ErrorMessage;
                    return;
                }
            }
        }

        var executablePath = game.SelectedExecutablePath;
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            var discovered = _installationService.FindInstalledExecutables(game.Slug, InstallRootPath);
            ApplyInstalledExecutables(game, discovered);
            executablePath = game.SelectedExecutablePath;
        }

        if (string.IsNullOrWhiteSpace(executablePath))
        {
            ErrorMessage = game.IsExecutableSelectionRequired
                ? $"Selecione qual arquivo executar para iniciar {game.Title}."
                : $"O jogo {game.Title} ainda não está instalado no computador.";
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                WorkingDirectory = Path.GetDirectoryName(executablePath) ?? string.Empty,
                UseShellExecute = false
            };
            if (!string.IsNullOrWhiteSpace(_apiClient.AccessToken))
            {
                startInfo.Environment["ONFIRE_ACCESS_TOKEN"] = _apiClient.AccessToken;
            }
            if (_apiClient.BaseAddress is { } apiBaseAddress)
            {
                startInfo.Environment["ONFIRE_API_BASE_URL"] = apiBaseAddress.AbsoluteUri.TrimEnd('/');
            }

            Process.Start(startInfo);
            game.LastPlayed = "Agora";
            StatusMessage = $"Iniciando {game.Title}...";
            if (MinimizeToTrayOnGameLaunch)
            {
                RequestMinimizeWindow?.Invoke();
            }
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Não foi possível abrir {game.Title}: {exception.Message}";
        }
    }

    [RelayCommand]
    private void OpenGameFolder(LibraryGameViewModel? targetGame)
    {
        var game = targetGame ?? SelectedGame;
        if (game is null)
        {
            return;
        }

        try
        {
            var exeDir = !string.IsNullOrWhiteSpace(game.SelectedExecutablePath)
                ? Path.GetDirectoryName(game.SelectedExecutablePath)
                : null;
            var targetDir = !string.IsNullOrWhiteSpace(exeDir) && Directory.Exists(exeDir)
                ? exeDir
                : InstallRootPath;
            Directory.CreateDirectory(targetDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = targetDir,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Não foi possível abrir a pasta do jogo: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task UninstallSelectedGameAsync(LibraryGameViewModel? targetGame)
    {
        var game = targetGame ?? SelectedGame;
        if (game is null || !game.IsInstalled || game.IsDownloading)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        try
        {
            var removed = await Task.Run(() => _installationService.UninstallGame(game.Slug, InstallRootPath));
            ApplyInstalledExecutables(game, []);
            game.Status = game.IsWindowsBuildAvailable
                ? "Disponível para download"
                : game.IsWebGlBuildAvailable
                    ? "Disponível em WebGL"
                    : "Na biblioteca";
            ApplyLibraryFilters();
            RebuildQuickLaunch();
            StatusMessage = removed
                ? $"{game.Title} desinstalado do computador."
                : $"Vínculo local de {game.Title} removido.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"Não foi possível desinstalar {game.Title}. Feche o jogo caso esteja aberto.";
        }
    }

    [RelayCommand]
    private async Task PlayWebGlBuildAsync(LibraryGameViewModel? targetGame)
    {
        var game = targetGame ?? SelectedGame;
        if (game is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        try
        {
            var access = await _apiClient.GetBuildAccessAsync(game.Slug, "webgl", CancellationToken.None);
            if (!Uri.TryCreate(access.Url, UriKind.Absolute, out var webGlUri)
                || webGlUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("O link da versão WebGL é inválido.");
            }

            OpenExternalHttpsUrl(webGlUri);
            StatusMessage = $"{game.Title} aberto no navegador (WebGL).";
        }
        catch (Exception exception)
        {
            ErrorMessage = MapFriendlyError(exception, $"Não foi possível abrir {game.Title} no navegador.");
        }
    }

    [RelayCommand]
    private void OpenStoreGameWeb(StoreGameViewModel? game)
    {
        OpenExternalHttpsUrl(game is not null ? PlatformLinks.GamePage(game.Slug) : PlatformLinks.Store);
    }

    [RelayCommand]
    private void SelectProfileIcon(string? iconIdText)
    {
        if (int.TryParse(iconIdText, out var iconId) && iconId is >= 1 and <= 16)
        {
            ProfileIconId = iconId;
            OnPropertyChanged(nameof(SelectedProfileAvatarHex));
        }
    }

    [RelayCommand]
    private void SelectBannerTheme(string? themeIdText)
    {
        if (int.TryParse(themeIdText, out var themeId) && themeId is >= 1 and <= 12)
        {
            BannerThemeId = themeId;
            OnPropertyChanged(nameof(SelectedBannerColorHex));
        }
    }

    [RelayCommand]
    private async Task SaveProfileAsync()
    {
        ProfileErrorMessage = string.Empty;
        ProfileStatusMessage = string.Empty;

        var trimmedName = ProfileName.Trim();
        if (trimmedName.Length < 3 || trimmedName.Length > 24)
        {
            ProfileErrorMessage = "A gamertag precisa ter entre 3 e 24 caracteres.";
            return;
        }

        if (trimmedName.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '_'))
        {
            ProfileErrorMessage = "Use apenas letras, números e underline (_) na gamertag.";
            return;
        }

        IsBusy = true;
        BusyText = "Salvando perfil...";

        try
        {
            var updated = await _apiClient.UpdateProfileAsync(
                new UpdatePlayerProfileRequest(
                    PlayerName: trimmedName,
                    ProfileIconId: ProfileIconId,
                    Bio: string.IsNullOrWhiteSpace(ProfileBio) ? null : ProfileBio.Trim(),
                    BannerThemeId: BannerThemeId,
                    ProfileVisibility: ProfileVisibility,
                    LibraryVisibility: LibraryVisibility,
                    InventoryVisibility: InventoryVisibility,
                    FriendRequestPolicy: FriendRequestPolicy,
                    PreferredLanguage: PreferredLanguage),
                CancellationToken.None);

            ApplyLoadedProfile(updated);
            PersistLauncherSettings();
            ProfileStatusMessage = "Perfil e privacidade atualizados.";
            StatusMessage = "Perfil atualizado na ON FIRE.";
        }
        catch (Exception exception)
        {
            ProfileErrorMessage = MapFriendlyError(exception, "Não foi possível salvar o perfil.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        SecurityErrorMessage = string.Empty;
        SecurityStatusMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(CurrentPassword) || string.IsNullOrWhiteSpace(NewPassword))
        {
            SecurityErrorMessage = "Preencha sua senha atual e a nova senha.";
            return;
        }

        if (NewPassword.Length < 12)
        {
            SecurityErrorMessage = "A nova senha precisa ter no mínimo 12 caracteres.";
            return;
        }

        if (!string.Equals(NewPassword, ConfirmNewPassword, StringComparison.Ordinal))
        {
            SecurityErrorMessage = "A confirmação da nova senha não confere.";
            return;
        }

        IsBusy = true;
        BusyText = "Atualizando senha...";

        try
        {
            await _apiClient.ChangePasswordAsync(
                CurrentPassword,
                NewPassword,
                RevokeOtherSessionsOnPasswordChange,
                CancellationToken.None);

            CurrentPassword = string.Empty;
            NewPassword = string.Empty;
            ConfirmNewPassword = string.Empty;
            SecurityStatusMessage = "Senha alterada com sucesso.";
            await LoadSessionsAsync();
        }
        catch (Exception exception)
        {
            SecurityErrorMessage = MapFriendlyError(exception, "Não foi possível alterar a senha.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LoadSessionsAsync()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        try
        {
            var sessions = await _apiClient.GetSessionsAsync(CancellationToken.None);
            ActiveSessions.Clear();
            foreach (var session in sessions)
            {
                ActiveSessions.Add(new SessionDeviceViewModel
                {
                    FamilyId = session.FamilyId,
                    ClientPlatform = string.IsNullOrWhiteSpace(session.ClientPlatform) ? "Web" : session.ClientPlatform,
                    DeviceName = string.IsNullOrWhiteSpace(session.DeviceName) ? "Dispositivo conectado" : session.DeviceName,
                    LastUsedLabel = session.LastUsedAtUtc.HasValue
                        ? $"Último uso: {session.LastUsedAtUtc.Value.ToLocalTime():dd/MM/yyyy HH:mm}"
                        : $"Criado em: {session.CreatedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm}",
                    ExpiresLabel = $"Expira em {session.ExpiresAtUtc.ToLocalTime():dd/MM/yyyy}"
                });
            }
        }
        catch
        {
        }
    }

    [RelayCommand]
    private async Task RevokeSessionAsync(SessionDeviceViewModel? session)
    {
        if (session is null || !IsAuthenticated)
        {
            return;
        }

        try
        {
            await _apiClient.RevokeSessionAsync(session.FamilyId, CancellationToken.None);
            ActiveSessions.Remove(session);
            SecurityStatusMessage = $"Sessão em '{session.DeviceName}' encerrada.";
        }
        catch (Exception exception)
        {
            SecurityErrorMessage = MapFriendlyError(exception, "Não foi possível encerrar a sessão.");
        }
    }

    [RelayCommand]
    private async Task RevokeOtherSessionsAsync()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        try
        {
            await _apiClient.RevokeOtherSessionsAsync(CancellationToken.None);
            SecurityStatusMessage = "Todas as outras sessões foram desconectadas.";
            await LoadSessionsAsync();
        }
        catch (Exception exception)
        {
            SecurityErrorMessage = MapFriendlyError(exception, "Não foi possível desconectar outros dispositivos.");
        }
    }

    [RelayCommand]
    private void OpenDesktopSettings()
    {
        ActiveSection = "ProfileSettings";
        SelectedSettingsSubTab = "Desktop";
        IsStudioDetailOpen = false;
        IsGameDetailOpen = false;
    }

    [RelayCommand]
    private void OpenInstallRootFolder()
    {
        try
        {
            var target = string.IsNullOrWhiteSpace(InstallRootPath)
                ? LauncherSettingsStore.DefaultInstallRootPath
                : InstallRootPath.Trim();
            Directory.CreateDirectory(target);
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Não foi possível abrir a pasta de instalação: {exception.Message}";
        }
    }

    [RelayCommand]
    private void ResetDefaultInstallRootPath()
    {
        SetInstallRootPath(LauncherSettingsStore.DefaultInstallRootPath);
    }

    [RelayCommand]
    private void SaveLauncherPreferences()
    {
        PersistLauncherSettings();
        ApplyWindowsStartupPreference(LaunchAtStartup);
        StatusMessage = "Preferências do Desktop ON FIRE salvas.";
    }

    private static void ApplyWindowsStartupPreference(bool enable)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            using var runKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run",
                writable: true);
            if (runKey is null)
            {
                return;
            }

            const string appValueName = "OnFireLauncher";
            if (!enable)
            {
                runKey.DeleteValue(appValueName, throwOnMissingValue: false);
                return;
            }

            var processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath))
            {
                runKey.SetValue(appValueName, $"\"{processPath}\"");
            }
        }
        catch
        {
        }
    }

    [RelayCommand]
    private async Task SearchPlayersAsync()
    {
        SocialFeedbackMessage = string.Empty;
        var q = SocialSearchQuery.Trim();
        if (q.Length < 3)
        {
            SocialFeedbackMessage = "Digite pelo menos 3 caracteres para buscar uma gamertag.";
            return;
        }

        try
        {
            var results = await _apiClient.SearchPlayersAsync(q, CancellationToken.None);
            SocialSearchResults.Clear();
            foreach (var result in results)
            {
                SocialSearchResults.Add(new SocialSearchResultViewModel
                {
                    UserId = result.UserId,
                    PlayerName = result.PlayerName,
                    ProfileIconId = result.ProfileIconId
                });
            }

            if (SocialSearchResults.Count == 0)
            {
                SocialFeedbackMessage = "Nenhum jogador encontrado com essa gamertag.";
            }
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Erro ao buscar jogadores.");
        }
    }

    [RelayCommand]
    private async Task SendFriendRequestAsync(SocialSearchResultViewModel? target)
    {
        if (target is null)
        {
            return;
        }

        try
        {
            await _apiClient.SendFriendRequestAsync(target.UserId, CancellationToken.None);
            target.RequestSent = true;
            SocialFeedbackMessage = $"Pedido de amizade enviado para {target.PlayerName}.";
            await LoadSocialStateAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível enviar pedido.");
        }
    }

    [RelayCommand]
    private async Task AcceptFriendRequestAsync(SocialRequestViewModel? request)
    {
        if (request is null)
        {
            return;
        }

        try
        {
            await _apiClient.AcceptFriendRequestAsync(request.RequestId, CancellationToken.None);
            SocialFeedbackMessage = $"{request.PlayerName} agora está na sua lista de amigos.";
            await LoadSocialStateAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível aceitar pedido.");
        }
    }

    [RelayCommand]
    private async Task DeclineFriendRequestAsync(SocialRequestViewModel? request)
    {
        if (request is null)
        {
            return;
        }

        try
        {
            await _apiClient.DeclineFriendRequestAsync(request.RequestId, CancellationToken.None);
            await LoadSocialStateAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível recusar pedido.");
        }
    }

    [RelayCommand]
    private async Task CancelFriendRequestAsync(SocialRequestViewModel? request)
    {
        if (request is null)
        {
            return;
        }

        try
        {
            await _apiClient.CancelFriendRequestAsync(request.RequestId, CancellationToken.None);
            await LoadSocialStateAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível cancelar pedido.");
        }
    }

    [RelayCommand]
    private async Task RemoveFriendAsync(SocialFriendViewModel? friend)
    {
        if (friend is null)
        {
            return;
        }

        try
        {
            await _apiClient.RemoveFriendAsync(friend.UserId, CancellationToken.None);
            if (SelectedChatFriend?.UserId == friend.UserId)
            {
                SelectedChatFriend = null;
                ChatMessages.Clear();
            }

            await LoadSocialStateAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível remover amigo.");
        }
    }

    [RelayCommand]
    private async Task BlockFriendAsync(SocialFriendViewModel? friend)
    {
        if (friend is null)
        {
            return;
        }

        try
        {
            await _apiClient.BlockPlayerAsync(friend.UserId, CancellationToken.None);
            if (SelectedChatFriend?.UserId == friend.UserId)
            {
                SelectedChatFriend = null;
                ChatMessages.Clear();
            }

            SocialFeedbackMessage = $"{friend.PlayerName} foi bloqueado.";
            await LoadSocialStateAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível bloquear.");
        }
    }

    [RelayCommand]
    private async Task UnblockPlayerAsync(SocialBlockedViewModel? blocked)
    {
        if (blocked is null)
        {
            return;
        }

        try
        {
            await _apiClient.UnblockPlayerAsync(blocked.UserId, CancellationToken.None);
            await LoadSocialStateAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível desbloquear.");
        }
    }

    [RelayCommand]
    private async Task SelectChatFriendAsync(SocialFriendViewModel? friend)
    {
        if (friend is null)
        {
            return;
        }

        SelectedChatFriend = friend;
        friend.UnreadCount = 0;
        OnPropertyChanged(nameof(HasSelectedChatFriend));
        OnPropertyChanged(nameof(CurrentChatHeader));

        ChatMessages.Clear();
        try
        {
            var history = await _apiClient.GetChatHistoryAsync(friend.UserId, 1, 50, CancellationToken.None);
            foreach (var message in history.Messages.OrderBy(item => item.CreatedAtUtc))
            {
                ChatMessages.Add(MapChatMessage(message, friend.PlayerName));
            }

            if (_chatRealtime.IsConnected)
            {
                await _chatRealtime.JoinConversationAsync(friend.UserId, CancellationToken.None);
                await _chatRealtime.MarkAsReadAsync(friend.UserId, CancellationToken.None);
            }
            else
            {
                await _apiClient.MarkConversationReadAsync(friend.UserId, CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível carregar o histórico de chat.");
        }
    }

    [RelayCommand]
    private async Task SendChatMessageAsync()
    {
        if (SelectedChatFriend is null)
        {
            return;
        }

        var trimmed = ChatDraftText.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 2000)
        {
            return;
        }

        try
        {
            if (!_chatRealtime.IsConnected && _apiClient.BaseAddress is not null)
            {
                await _chatRealtime.ConnectAsync(
                    _apiClient.BaseAddress,
                    () => _apiClient.AccessToken,
                    CancellationToken.None);
                await _chatRealtime.JoinConversationAsync(SelectedChatFriend.UserId, CancellationToken.None);
            }

            await _chatRealtime.SendMessageAsync(SelectedChatFriend.UserId, trimmed, CancellationToken.None);
            ChatDraftText = string.Empty;
        }
        catch (Exception exception)
        {
            SocialFeedbackMessage = MapFriendlyError(exception, "Não foi possível enviar a mensagem.");
        }
    }

    [RelayCommand]
    private async Task MarkNotificationReadAsync(NotificationItemViewModel? item)
    {
        if (item is null || item.IsRead)
        {
            return;
        }

        try
        {
            await _apiClient.MarkNotificationReadAsync(item.Id, CancellationToken.None);
            item.IsRead = true;
            UnreadNotificationsCount = Math.Max(0, UnreadNotificationsCount - 1);
            OnPropertyChanged(nameof(HasUnreadNotifications));
        }
        catch
        {
        }
    }

    [RelayCommand]
    private async Task MarkAllNotificationsReadAsync()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        try
        {
            await _apiClient.MarkAllNotificationsReadAsync(CancellationToken.None);
            foreach (var item in Notifications)
            {
                item.IsRead = true;
            }

            UnreadNotificationsCount = 0;
            OnPropertyChanged(nameof(HasUnreadNotifications));
        }
        catch
        {
        }
    }

    [RelayCommand]
    private async Task DownloadAndApplyUpdateAsync()
    {
        if (_availableUpdate is null || IsUpdatingLauncher)
        {
            return;
        }

        IsUpdatingLauncher = true;
        IsStartupUpdateGateVisible = true;
        StartupGateTitle = $"Atualizando ON FIRE Launcher para v{_availableUpdate.TargetFullRelease.Version}";
        StartupGateStatus = "Baixando atualização (0%)...";
        LauncherUpdateProgress = 0;
        LauncherUpdateMessage = "Baixando atualização do ON FIRE Launcher...";

        try
        {
            var progress = new Progress<int>(percent =>
            {
                LauncherUpdateProgress = percent;
                StartupGateStatus = $"Baixando atualização ({percent}%)...";
                LauncherUpdateMessage = $"Baixando atualização ({percent}%)...";
            });

            await _updateService.DownloadUpdatesAsync(_availableUpdate, progress, CancellationToken.None);
            StartupGateStatus = "Aplicando atualização e reiniciando...";
            LauncherUpdateMessage = "Reiniciando para aplicar atualização...";
            PrepareForShutdown();
            RequestExplicitShutdown?.Invoke();
            _updateService.ApplyUpdatesAndRestart(_availableUpdate, []);
        }
        catch (Exception exception)
        {
            IsUpdatingLauncher = false;
            IsStartupUpdateGateVisible = false;
            LauncherUpdateMessage = $"Falha ao atualizar: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task CheckForLauncherUpdatesManualAsync()
    {
        if (!_updateService.IsInstalled)
        {
            StatusMessage = $"Você está rodando em modo portátil/dev ({LauncherVersionLabel}). Auto-update funciona no aplicativo instalado.";
            return;
        }

        IsStartupUpdateGateVisible = true;
        StartupGateTitle = "ON FIRE Launcher";
        StartupGateStatus = "Verificando atualizações...";
        try
        {
            var updateFound = await CheckAndAutoUpdateAsync(CancellationToken.None);
            if (updateFound == false && !IsUpdatingLauncher)
            {
                StatusMessage = $"Seu ON FIRE Launcher já está na versão mais recente ({LauncherVersionLabel}).";
            }
        }
        finally
        {
            if (!IsUpdatingLauncher)
            {
                IsStartupUpdateGateVisible = false;
            }
        }
    }

    [RelayCommand]
    private Task RetryStartupChecksAsync() =>
        RunStartupChecksAsync(CancellationToken.None);

    public async Task RunStartupChecksAsync(CancellationToken cancellationToken)
    {
        IsStartupReady = false;
        IsStartupCheckFailed = false;
        ErrorMessage = string.Empty;
        IsStartupUpdateGateVisible = true;
        StartupGateTitle = "ON FIRE Launcher";
        StartupGateStatus = "Verificando conexão com a plataforma...";

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
            await _apiClient.CheckConnectivityAsync(timeoutCts.Token);

            if (_updateService.IsInstalled)
            {
                StartupGateStatus = "Verificando atualizações do launcher...";
                var updateFound = await CheckAndAutoUpdateAsync(timeoutCts.Token);
                if (updateFound is null)
                {
                    IsStartupCheckFailed = true;
                    ErrorMessage = "Não foi possível confirmar se o launcher está atualizado. Tente novamente.";
                    return;
                }

                if (updateFound.Value && !IsUpdatingLauncher)
                {
                    IsStartupCheckFailed = true;
                    ErrorMessage = LauncherUpdateMessage;
                    return;
                }
            }

            IsStartupReady = true;
        }
        catch (HttpRequestException exception)
        {
            IsStartupCheckFailed = true;
            ErrorMessage = $"Não foi possível conectar à plataforma ON FIRE. Verifique sua internet e tente novamente. {exception.Message}";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            IsStartupCheckFailed = true;
            ErrorMessage = "A conexão com a plataforma expirou. Verifique sua internet e tente novamente.";
        }
        finally
        {
            if (!IsUpdatingLauncher)
            {
                IsStartupUpdateGateVisible = false;
            }
        }
    }

    private async Task<bool?> CheckAndAutoUpdateAsync(CancellationToken cancellationToken)
    {
        if (!_updateService.IsInstalled)
        {
            return false;
        }

        _availableUpdate = null;
        IsLauncherUpdateAvailable = false;
        try
        {
            _availableUpdate = await _updateService.CheckForUpdatesAsync();
        }
        catch (HttpRequestException exception)
        {
            ReportUpdateCheckFailure(exception);
            return null;
        }
        catch (JsonException exception)
        {
            ReportUpdateCheckFailure(exception);
            return null;
        }
        catch (IOException exception)
        {
            ReportUpdateCheckFailure(exception);
            return null;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            ReportUpdateCheckFailure(exception);
            return null;
        }
        catch (TimeoutException exception)
        {
            ReportUpdateCheckFailure(exception);
            return null;
        }

        if (_availableUpdate is null)
        {
            return false;
        }

        IsLauncherUpdateAvailable = true;
        LauncherUpdateMessage =
            $"Atualização v{_availableUpdate.TargetFullRelease.Version} disponível (atual: {LauncherVersionLabel}).";
        await DownloadAndApplyUpdateAsync();
        return true;
    }

    private void ReportUpdateCheckFailure(Exception exception)
    {
        const string message = "Não foi possível verificar atualizações do launcher.";
        StatusMessage = string.IsNullOrWhiteSpace(exception.Message)
            ? message
            : $"{message} Detalhe: {exception.Message}";
    }

    public async Task HandleLaunchUriAsync(string launchUri, CancellationToken cancellationToken)
    {
        if (!LauncherProtocol.TryGetGameSlug(launchUri, out var slug))
        {
            return;
        }

        if (!IsAuthenticated)
        {
            _pendingLaunchUri = launchUri;
            StatusMessage = $"Entre para iniciar '{slug}' pelo ON FIRE Launcher.";
            return;
        }

        var match = Games.FirstOrDefault(game =>
            string.Equals(game.Slug, slug, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            await LoadLibraryAsync(cancellationToken);
            match = Games.FirstOrDefault(game =>
                string.Equals(game.Slug, slug, StringComparison.OrdinalIgnoreCase));
        }

        if (match is null)
        {
            ErrorMessage = $"O jogo '{slug}' não está disponível na sua biblioteca.";
            return;
        }

        SelectGame(match);
        await PlayPrimaryActionAsync(match);
    }

    private async Task LoadAuthenticatedStateAsync(CancellationToken cancellationToken)
    {
        var profileTask = _apiClient.GetProfileAsync(cancellationToken);
        var libraryTask = LoadLibraryAsync(cancellationToken);
        var storeTask = LoadStoreGamesAsync();
        var notificationsTask = LoadNotificationsAsync(cancellationToken);
        var socialTask = LoadSocialStateAsync(cancellationToken);
        var achievementsTask = Task.WhenAll(LoadPlatformAchievementsAsync(), LoadGameAchievementsAsync());
        var sessionsTask = LoadSessionsAsync();
        var commerceTask = Task.WhenAll(LoadTopSellersAsync(), Wallet.RefreshAsync(), LoadCurrentUserAsync(cancellationToken));

        var profile = await profileTask;
        ApplyLoadedProfile(profile);

        await Task.WhenAll(libraryTask, storeTask, notificationsTask, socialTask, achievementsTask, sessionsTask, commerceTask);

        if (_apiClient.BaseAddress is not null)
        {
            try
            {
                await _chatRealtime.ConnectAsync(
                    _apiClient.BaseAddress,
                    () => _apiClient.AccessToken,
                    cancellationToken);
            }
            catch
            {
                IsChatRealtimeConnected = false;
            }
        }
    }

    private async Task LoadLibraryAsync(CancellationToken cancellationToken)
    {
        var items = await _apiClient.GetLibraryAsync(cancellationToken);
        var previousSlug = SelectedGame?.Slug;

        Games.Clear();
        foreach (var item in items
                     .OrderByDescending(entry => entry.LastPlayedAtUtc ?? DateTimeOffset.MinValue)
                     .ThenBy(entry => entry.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            var gameVm = new LibraryGameViewModel
            {
                Slug = item.Slug,
                Title = item.Title,
                Description = string.IsNullOrWhiteSpace(item.Description)
                    ? "Jogo disponível na sua conta ON FIRE."
                    : item.Description,
                Genre = "ON FIRE",
                StudioName = string.IsNullOrWhiteSpace(item.StudioName) ? "ON FIRE Studio" : item.StudioName,
                StudioSlug = item.StudioSlug ?? string.Empty,
                CoverInitial = string.IsNullOrWhiteSpace(item.Title) ? "O" : item.Title[..1].ToUpperInvariant(),
                CoverAccentHex = GetGameAccentHex(item.Slug),
                IsOwned = item.IsOwned,
                IsFavorite = item.IsFavorite,
                IsWindowsBuildAvailable = item.WindowsBuildAvailable,
                IsWebGlBuildAvailable = item.WebGlBuildAvailable,
                LastLaunchedPlatform = item.LastLaunchedPlatform,
                IconUrl = item.IconUrl,
                LastPlayedAtUtc = item.LastPlayedAtUtc,
                TotalPlaytimeSeconds = item.TotalPlaytimeSeconds,
                InstalledVersion = string.IsNullOrWhiteSpace(item.LatestVersion) ? "1.0.0" : item.LatestVersion
            };

            var installed = _installationService.FindInstalledExecutables(item.Slug, InstallRootPath);
            ApplyInstalledExecutables(gameVm, installed);

            if (!gameVm.IsInstalled)
            {
                gameVm.Status = gameVm.IsWindowsBuildAvailable
                    ? "Disponível para download"
                    : gameVm.IsWebGlBuildAvailable
                        ? "Disponível em WebGL"
                        : "Na biblioteca";
            }

            Games.Add(gameVm);
        }

        SelectedGame = Games.FirstOrDefault(item =>
            string.Equals(item.Slug, previousSlug, StringComparison.OrdinalIgnoreCase))
            ?? Games.FirstOrDefault();

        ApplyLibraryFilters();
        RebuildQuickLaunch();
        RebuildContinuePlaying();
        _ = CheckInstalledGameUpdatesAsync();
    }

    /// <summary>Flags every installed game whose published build changed and tells the player to update it.</summary>
    private async Task CheckInstalledGameUpdatesAsync()
    {
        var outdated = new List<string>();
        foreach (var game in Games.Where(item => item.IsInstalled && item.IsWindowsBuildAvailable).ToList())
        {
            if (await RefreshUpdateStateAsync(game, CancellationToken.None) == true)
            {
                outdated.Add(game.Title);
            }
        }

        if (outdated.Count > 0)
        {
            ApplyLibraryFilters();
            StatusMessage = outdated.Count == 1
                ? $"Atualização disponível para {outdated[0]}. Atualize para jogar."
                : $"Atualizações disponíveis: {string.Join(", ", outdated)}. Atualize para jogar.";
        }
    }

    /// <summary>
    /// Compares the installed copy with the published build. Returns null when the check could not run (offline,
    /// server without the endpoint), keeping the last known state.
    /// </summary>
    private async Task<bool?> RefreshUpdateStateAsync(LibraryGameViewModel game, CancellationToken cancellationToken)
    {
        try
        {
            var check = await _apiClient.GetBuildCheckAsync(game.Slug, "windows", cancellationToken);
            if (check is null || !Uri.TryCreate(check.Url, UriKind.Absolute, out var archiveUri))
            {
                return null;
            }

            var published = await _installationService.ProbeRemoteBuildAsync(archiveUri, cancellationToken);
            if (published is null)
            {
                return null;
            }

            game.IsUpdateAvailable = _installationService.IsOutdated(game.Slug, InstallRootPath, published);
            if (game.IsUpdateAvailable && !game.IsDownloading)
            {
                game.Status = "Atualização disponível";
            }

            return game.IsUpdateAvailable;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or TaskCanceledException)
        {
            return null;
        }
    }

    private void RebuildContinuePlaying()
    {
        ContinuePlaying.Clear();
        foreach (var game in Games.Where(game => game.IsOwned).Take(4))
        {
            ContinuePlaying.Add(game);
        }

        OnPropertyChanged(nameof(HasContinuePlaying));
    }

    private async Task LoadCurrentUserAsync(CancellationToken cancellationToken)
    {
        try
        {
            var me = await _apiClient.GetCurrentUserAsync(cancellationToken);
            CanOpenStudioDashboard = me.IsStudioMember || me.IsAdmin;
        }
        catch
        {
            CanOpenStudioDashboard = false;
        }
    }

    private async Task LoadNotificationsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var feed = await _apiClient.GetNotificationsAsync(25, cancellationToken);
            Notifications.Clear();
            foreach (var item in feed.Items)
            {
                Notifications.Add(new NotificationItemViewModel
                {
                    Id = item.Id,
                    Title = item.Title,
                    Body = item.Body,
                    TimestampLabel = item.CreatedAtUtc.ToLocalTime().ToString("dd/MM HH:mm"),
                    IsRead = item.IsRead
                });
            }

            UnreadNotificationsCount = feed.UnreadCount;
            OnPropertyChanged(nameof(HasUnreadNotifications));
        }
        catch
        {
        }
    }

    private async Task LoadPlatformAchievementsAsync()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        try
        {
            var achievements = await _apiClient.GetPlatformAchievementsAsync(CancellationToken.None);
            PlatformAchievements.Clear();
            foreach (var item in achievements)
            {
                PlatformAchievements.Add(new PlatformAchievementViewModel
                {
                    Code = item.Code,
                    Name = item.Name,
                    Description = item.Description ?? string.Empty,
                    Points = item.Points,
                    ProgressCurrent = item.ProgressCurrent,
                    TargetProgress = item.TargetProgress,
                    IsCompleted = item.CompletedAtUtc.HasValue,
                    CompletedAtUtc = item.CompletedAtUtc,
                    GlobalUnlockPercent = item.GlobalUnlockPercent,
                    IconGlyph = PlatformAchievementViewModel.GlyphFor(item.BadgeIconKey)
                });
            }

            OnPropertyChanged(nameof(PlatformAchievementsUnlocked));
            OnPropertyChanged(nameof(PlatformAchievementsPercent));
            OnPropertyChanged(nameof(PlatformAchievementsSummary));
        }
        catch
        {
        }
    }

    private async Task LoadGameAchievementsAsync()
    {
        if (!IsAuthenticated)
        {
            return;
        }

        try
        {
            var groups = await _apiClient.GetGameAchievementsAsync(CancellationToken.None);
            var previousSlug = SelectedAchievementGame?.Slug;
            GameAchievementGroups.Clear();
            foreach (var group in groups)
            {
                var vm = new GameAchievementGroupViewModel
                {
                    Slug = group.Slug,
                    Name = group.Name,
                    UnlockedCount = group.UnlockedCount,
                    TotalCount = group.TotalCount
                };
                foreach (var item in group.Achievements)
                {
                    vm.Achievements.Add(new PlatformAchievementViewModel
                    {
                        Code = item.Code,
                        Name = item.Name,
                        Description = item.Description ?? string.Empty,
                        Points = item.Points,
                        ProgressCurrent = item.ProgressCurrent,
                        TargetProgress = item.TargetProgress,
                        IsCompleted = item.CompletedAtUtc.HasValue,
                        CompletedAtUtc = item.CompletedAtUtc,
                        GlobalUnlockPercent = item.GlobalUnlockPercent,
                        IconGlyph = "🏆"
                    });
                }

                GameAchievementGroups.Add(vm);
            }

            SelectedAchievementGame = GameAchievementGroups.FirstOrDefault(g => g.Slug == previousSlug)
                ?? GameAchievementGroups.FirstOrDefault();
            OnPropertyChanged(nameof(HasGameAchievements));
            OnPropertyChanged(nameof(HasNoGameAchievements));
            OnPropertyChanged(nameof(GamesAchievementsTabLabel));
        }
        catch
        {
        }
    }

    private async Task LoadSocialStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            var friendsTask = _apiClient.GetFriendsAsync(cancellationToken);
            var incomingTask = _apiClient.GetIncomingFriendRequestsAsync(cancellationToken);
            var outgoingTask = _apiClient.GetOutgoingFriendRequestsAsync(cancellationToken);
            var blockedTask = _apiClient.GetBlockedPlayersAsync(cancellationToken);
            var conversationsTask = _apiClient.GetChatConversationsAsync(cancellationToken);

            await Task.WhenAll(friendsTask, incomingTask, outgoingTask, blockedTask, conversationsTask);

            var convByFriend = conversationsTask.Result.ToDictionary(c => c.FriendUserId);
            var selectedFriendId = SelectedChatFriend?.UserId;

            Friends.Clear();
            foreach (var friend in friendsTask.Result.OrderByDescending(f => f.IsOnline).ThenBy(f => f.PlayerName))
            {
                convByFriend.TryGetValue(friend.UserId, out var summary);
                var friendVm = new SocialFriendViewModel
                {
                    UserId = friend.UserId,
                    PlayerName = friend.PlayerName,
                    ProfileIconId = friend.ProfileIconId,
                    IsOnline = friend.IsOnline,
                    UnreadCount = summary?.UnreadCount ?? friend.UnreadCount,
                    LastMessagePreview = summary?.LastMessageContent ?? string.Empty
                };
                Friends.Add(friendVm);
            }

            if (selectedFriendId.HasValue)
            {
                SelectedChatFriend = Friends.FirstOrDefault(f => f.UserId == selectedFriendId.Value);
            }

            IncomingFriendRequests.Clear();
            foreach (var req in incomingTask.Result)
            {
                IncomingFriendRequests.Add(new SocialRequestViewModel
                {
                    RequestId = req.RequestId,
                    UserId = req.UserId,
                    PlayerName = req.PlayerName,
                    ProfileIconId = req.ProfileIconId,
                    CreatedAtLabel = req.CreatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy"),
                    IsIncoming = true
                });
            }

            OutgoingFriendRequests.Clear();
            foreach (var req in outgoingTask.Result)
            {
                OutgoingFriendRequests.Add(new SocialRequestViewModel
                {
                    RequestId = req.RequestId,
                    UserId = req.UserId,
                    PlayerName = req.PlayerName,
                    ProfileIconId = req.ProfileIconId,
                    CreatedAtLabel = req.CreatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy"),
                    IsIncoming = false
                });
            }

            BlockedPlayers.Clear();
            foreach (var blocked in blockedTask.Result)
            {
                BlockedPlayers.Add(new SocialBlockedViewModel
                {
                    UserId = blocked.UserId,
                    PlayerName = blocked.PlayerName,
                    BlockedAtLabel = blocked.BlockedAtUtc.ToLocalTime().ToString("dd/MM/yyyy")
                });
            }
        }
        catch
        {
        }
    }

    private void HandleRealtimeMessageReceived(ChatMessageResponse message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var activeFriend = SelectedChatFriend;
            if (activeFriend is null)
            {
                return;
            }

            var isForActiveConversation =
                (message.SenderUserId == activeFriend.UserId && message.RecipientUserId == _currentUserId)
                || (message.SenderUserId == _currentUserId && message.RecipientUserId == activeFriend.UserId);

            if (isForActiveConversation && !ChatMessages.Any(m => m.MessageId == message.MessageId))
            {
                ChatMessages.Add(MapChatMessage(message, activeFriend.PlayerName));
                activeFriend.LastMessagePreview = message.Content;
            }
        });
    }

    private void HandleRealtimeUnreadNotification(ChatMessageResponse message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var friend = Friends.FirstOrDefault(f => f.UserId == message.SenderUserId);
            if (friend is not null)
            {
                friend.LastMessagePreview = message.Content;
                if (SelectedChatFriend?.UserId != friend.UserId)
                {
                    friend.UnreadCount += 1;
                }
            }
        });
    }

    private SocialChatMessageViewModel MapChatMessage(ChatMessageResponse message, string friendName)
    {
        var fromMe = message.SenderUserId == _currentUserId;
        return new SocialChatMessageViewModel
        {
            MessageId = message.MessageId,
            SenderName = fromMe ? "Você" : friendName,
            Content = message.Content,
            TimestampLabel = message.CreatedAtUtc.ToLocalTime().ToString("HH:mm"),
            IsFromMe = fromMe
        };
    }

    private void ApplyLoadedProfile(PlayerProfileResponse profile)
    {
        _currentUserId = profile.UserId;
        _loadedProfileName = profile.PlayerName ?? string.Empty;
        _loadedProfileIconId = profile.ProfileIconId is >= 1 and <= 16 ? profile.ProfileIconId : 1;
        _loadedProfileBio = profile.Bio ?? string.Empty;
        _loadedBannerThemeId = profile.BannerThemeId is >= 1 and <= 12 ? profile.BannerThemeId : 1;
        _loadedProfileVisibility = profile.ProfileVisibility;
        _loadedLibraryVisibility = profile.LibraryVisibility;
        _loadedInventoryVisibility = profile.InventoryVisibility;
        _loadedFriendRequestPolicy = profile.FriendRequestPolicy;
        _loadedPreferredLanguage = profile.PreferredLanguage;

        ProfileName = _loadedProfileName;
        ProfileIconId = _loadedProfileIconId;
        ProfileBio = _loadedProfileBio;
        BannerThemeId = _loadedBannerThemeId;
        PlatformLevel = profile.PlatformLevel;
        PlatformExperience = profile.PlatformExperience;
        ProfileVisibility = _loadedProfileVisibility;
        LibraryVisibility = _loadedLibraryVisibility;
        InventoryVisibility = _loadedInventoryVisibility;
        FriendRequestPolicy = _loadedFriendRequestPolicy;
        PreferredLanguage = _loadedPreferredLanguage;

        OnPropertyChanged(nameof(GreetingTitle));
        OnPropertyChanged(nameof(GreetingInitial));
        OnPropertyChanged(nameof(LevelBadgeText));
    }

    private void RefreshInstalledStatesForAllGames()
    {
        foreach (var game in Games)
        {
            var discovered = _installationService.FindInstalledExecutables(game.Slug, InstallRootPath);
            ApplyInstalledExecutables(game, discovered);
        }

        ApplyLibraryFilters();
        RebuildQuickLaunch();
    }

    private static void ApplyInstalledExecutables(LibraryGameViewModel game, IReadOnlyList<string> executables)
    {
        game.ExecutableCandidates.Clear();
        foreach (var executable in executables)
        {
            game.ExecutableCandidates.Add(executable);
        }

        game.IsInstalled = executables.Count > 0;
        if (executables.Count == 1)
        {
            game.SelectedExecutablePath = executables[0];
            game.IsExecutableSelectionRequired = false;
            game.Status = game.IsUpdateAvailable ? "Atualização disponível" : "Pronto para jogar";
        }
        else if (executables.Count > 1)
        {
            game.SelectedExecutablePath = null;
            game.IsExecutableSelectionRequired = true;
            game.Status = "Selecione o executável";
        }
        else
        {
            game.SelectedExecutablePath = null;
            game.IsExecutableSelectionRequired = false;
        }
    }

    private void ApplyLibraryFilters()
    {
        FilteredGames.Clear();
        foreach (var game in Games.Where(item => item.MatchesFilter(SelectedLibraryTab, LibrarySearchQuery)))
        {
            FilteredGames.Add(game);
        }

        OnPropertyChanged(nameof(HasFilteredGames));
        OnPropertyChanged(nameof(HasNoFilteredGames));
    }

    private void RebuildQuickLaunch()
    {
        QuickLaunchGames.Clear();
        foreach (var game in Games.OrderByDescending(g => g.IsInstalled).ThenByDescending(g => g.IsFavorite).Take(5))
        {
            QuickLaunchGames.Add(game);
        }

        OnPropertyChanged(nameof(HasQuickLaunchGames));
        TrayStateInvalidated?.Invoke();
    }

    partial void OnIsAuthenticatedChanged(bool value)
    {
        TrayStateInvalidated?.Invoke();
        OnPropertyChanged(nameof(IsFriendsOpen));
    }

    private static StoreGameViewModel MapStoreGameCard(StoreGameCardResponse card)
    {
        var priceText = FormatCurrencyPrice(card.PriceCents, card.DiscountPercent, out var origPrice, out var discountLabel);
        return new StoreGameViewModel
        {
            Slug = card.Slug,
            Title = card.Title,
            Tagline = card.Tagline ?? string.Empty,
            Genre = card.Category,
            Description = card.Tagline ?? "Experiência multiplataforma disponível na ON FIRE.",
            Price = priceText,
            OriginalPrice = origPrice,
            Discount = discountLabel,
            CoverInitial = string.IsNullOrWhiteSpace(card.Title) ? "O" : card.Title[..1].ToUpperInvariant(),
            AccentHex = GetGameAccentHex(card.Slug),
            StudioName = card.Studio?.Name ?? "ON FIRE Studio",
            StudioSlug = card.Studio?.Slug ?? string.Empty,
            IsStudioVerified = card.Studio?.IsVerified ?? false,
            SupportsWebGl = card.SupportsWebGl,
            SupportsWindows = card.SupportsWindows,
            SupportsMobile = card.SupportsMobile,
            IsFeatured = card.IsFeatured,
            IsPurchased = card.IsOwned,
            IsWishlisted = card.IsWishlisted,
            IconUrl = card.IconUrl,
            BannerUrl = card.BannerUrl,
            PriceCents = card.PriceCents,
            DiscountPercent = card.DiscountPercent,
            Category = card.Category
        };
    }

    private static StoreGameViewModel MapStoreGameDetail(StoreGameDetailResponse detail, StoreGameViewModel fallback)
    {
        var priceText = FormatCurrencyPrice(detail.PriceCents, detail.DiscountPercent, out var origPrice, out var discountLabel);
        return new StoreGameViewModel
        {
            Slug = detail.Slug,
            Title = detail.Title,
            Tagline = detail.Tagline ?? fallback.Tagline,
            Genre = detail.Category,
            Description = detail.Description ?? fallback.Description,
            Price = priceText,
            OriginalPrice = origPrice,
            Discount = discountLabel,
            CoverInitial = fallback.CoverInitial,
            AccentHex = fallback.AccentHex,
            StudioName = detail.Studio?.Name ?? fallback.StudioName,
            StudioSlug = detail.Studio?.Slug ?? fallback.StudioSlug,
            IsStudioVerified = detail.Studio?.IsVerified ?? fallback.IsStudioVerified,
            SupportsWebGl = detail.SupportsWebGl,
            SupportsWindows = detail.SupportsWindows,
            SupportsMobile = detail.SupportsMobile,
            IsPurchased = detail.IsOwned,
            IsWishlisted = detail.IsWishlisted,
            IsFeatured = fallback.IsFeatured,
            IconUrl = detail.IconUrl ?? fallback.IconUrl,
            BannerUrl = detail.BannerUrl ?? fallback.BannerUrl,
            PriceCents = detail.PriceCents,
            DiscountPercent = detail.DiscountPercent,
            Category = detail.Category,
            ReleaseDateUtc = detail.ReleaseDateUtc,
            LatestVersion = string.IsNullOrWhiteSpace(detail.LatestVersion) ? "1.0.0" : detail.LatestVersion,
            MinRequirementsSummary = ParseRequirementsSummary(detail.MinRequirementsJson, "Windows 10/11 64-bit · 8 GB RAM · DirectX 11"),
            RecRequirementsSummary = ParseRequirementsSummary(detail.RecRequirementsJson, "Windows 11 64-bit · 16 GB RAM · SSD 10 GB")
        };
    }

    private static string ParseRequirementsSummary(string? json, string fallback)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return fallback;
        }

        try
        {
            var spec = JsonSerializer.Deserialize<GameRequirementSpec>(json, RequirementJsonOptions);
            if (spec is null)
            {
                return fallback;
            }

            var parts = new[] { spec.Os, spec.Cpu, spec.Ram, spec.Gpu, spec.Storage }
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .ToArray();

            return parts.Length > 0 ? string.Join(" · ", parts) : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static string FormatCurrencyPrice(int priceCents, int discountPercent, out string originalPrice, out string discountLabel)
    {
        originalPrice = string.Empty;
        discountLabel = string.Empty;

        if (priceCents <= 0)
        {
            return "Gratuito";
        }

        var full = priceCents / 100m;
        if (discountPercent > 0)
        {
            var finalValue = full * (100 - Math.Clamp(discountPercent, 1, 95)) / 100m;
            originalPrice = $"R$ {full:0.00}".Replace('.', ',');
            discountLabel = $"-{discountPercent}%";
            return $"R$ {finalValue:0.00}".Replace('.', ',');
        }

        return $"R$ {full:0.00}".Replace('.', ',');
    }

    private void SeedStorePlaceholders()
    {
        StoreGames.Clear();
        StoreGames.Add(new StoreGameViewModel
        {
            Slug = "dash-and-crash",
            Title = "Dash & Crash",
            Tagline = "Corrida arcade de alta octanagem com partidas no navegador e Desktop.",
            Genre = "Corrida · Ação",
            Description = "Acelere em circuitos competitivos com física arcade precisa e ranqueamento global.",
            Price = "Gratuito",
            CoverInitial = "D",
            AccentHex = "#F97316",
            StudioName = "ON FIRE Studio",
            StudioSlug = "on-fire-studio",
            IsStudioVerified = true,
            SupportsWebGl = true,
            SupportsWindows = true,
            SupportsMobile = true,
            IsFeatured = true
        });
        StoreGames.Add(new StoreGameViewModel
        {
            Slug = "ember-protocol",
            Title = "Ember Protocol",
            Tagline = "Ação tática cooperativa com suporte completo Windows & WebGL.",
            Genre = "Ação · Tático",
            Description = "Monte sua equipe dentro do jogo e avance pelas zonas industriais.",
            Price = "R$ 39,92",
            OriginalPrice = "R$ 49,90",
            Discount = "-20%",
            PriceCents = 4990,
            DiscountPercent = 20,
            CoverInitial = "E",
            AccentHex = "#38BDF8",
            StudioName = "Ignition Labs",
            StudioSlug = "ignition-labs",
            IsStudioVerified = true,
            SupportsWebGl = true,
            SupportsWindows = true
        });
    }

    private static string FormatSizePair(double downloadedMb, double totalMb)
    {
        if (totalMb >= 1024)
        {
            return $"{downloadedMb / 1024.0:0.0} GB / {totalMb / 1024.0:0.0} GB";
        }

        return $"{downloadedMb:0} MB / {totalMb:0} MB";
    }

    private static string FormatSingleSize(double mb) =>
        mb >= 1024 ? $"{mb / 1024.0:0.0} GB" : $"{mb:0} MB";

    private static string FormatEta(TimeSpan eta)
    {
        if (eta.TotalHours >= 1)
        {
            return $"~{Math.Ceiling(eta.TotalHours):0} h restantes";
        }

        if (eta.TotalMinutes >= 1)
        {
            return $"~{Math.Ceiling(eta.TotalMinutes):0} min restantes";
        }

        return $"~{Math.Max(1, Math.Ceiling(eta.TotalSeconds)):0} s restantes";
    }

    private static string GetGameAccentHex(string slug)
    {
        var palette = new[] { "#F97316", "#38BDF8", "#FBBF24", "#22C55E", "#A855F7" };
        var hash = Math.Abs(StringComparer.OrdinalIgnoreCase.GetHashCode(slug));
        return palette[hash % palette.Length];
    }

    private static string GetAvatarAccentHex(int iconId) =>
        LauncherAvatarCatalog.GetAccentHex(iconId);

    private static string GetBannerAccentHex(int bannerId) => bannerId switch
    {
        2 => "#1E3A5F",
        3 => "#2C1810",
        4 => "#1B2E28",
        _ => "#162033"
    };

    private static string MapFriendlyError(Exception exception, string fallback) =>
        exception switch
        {
            PlatformApiException apiException => apiException.Message,
            HttpRequestException => "Sem conexão com o servidor ON FIRE. Verifique sua internet e tente novamente.",
            _ when string.IsNullOrWhiteSpace(exception.Message) => fallback,
            _ => exception.Message
        };

    private static void OpenExternalHttpsUrl(Uri uri)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = uri.AbsoluteUri,
            UseShellExecute = true
        });
    }

    partial void OnActiveSectionChanged(string value)
    {
        OnPropertyChanged(nameof(IsStoreSection));
        OnPropertyChanged(nameof(IsLibrarySection));
        OnPropertyChanged(nameof(IsDownloadsSection));
        OnPropertyChanged(nameof(IsCommunitySection));
        OnPropertyChanged(nameof(IsWalletSection));
        OnPropertyChanged(nameof(IsMarketSection));
        OnPropertyChanged(nameof(IsProfileSettingsSection));
        OnPropertyChanged(nameof(IsAchievementsSection));
    }

    partial void OnSelectedAchievementsTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsAchievementsTabPlatform));
        OnPropertyChanged(nameof(IsAchievementsTabGames));
    }

    partial void OnSelectedAchievementGameChanged(GameAchievementGroupViewModel? value) =>
        OnPropertyChanged(nameof(HasSelectedAchievementGame));

    partial void OnSelectedLibraryTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsLibraryTabAll));
        OnPropertyChanged(nameof(IsLibraryTabInstalled));
        OnPropertyChanged(nameof(IsLibraryTabDownloads));
        OnPropertyChanged(nameof(IsLibraryTabFavorites));
    }

    partial void OnLibrarySearchQueryChanged(string value) => ApplyLibraryFilters();

    partial void OnActiveSocialTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsSocialTabFriends));
        OnPropertyChanged(nameof(IsSocialTabSearch));
        OnPropertyChanged(nameof(IsSocialTabRequests));
        OnPropertyChanged(nameof(IsSocialTabBlocked));
    }

    partial void OnSelectedSettingsSubTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsSettingsTabProfile));
        OnPropertyChanged(nameof(IsSettingsTabSecurity));
        OnPropertyChanged(nameof(IsSettingsTabDesktop));
        OnPropertyChanged(nameof(IsSettingsTabAchievements));
    }

    partial void OnSelectedGameChanged(LibraryGameViewModel? value) => OnPropertyChanged(nameof(HasSelectedGame));
    partial void OnChatDraftTextChanged(string value) => OnPropertyChanged(nameof(ChatCharacterCounter));
    // Once signed in, status and error messages are shown as toasts instead of banners.
    partial void OnErrorMessageChanged(string value)
    {
        if (IsAuthenticated && !string.IsNullOrWhiteSpace(value))
        {
            PushToast("Algo deu errado", value, "error");
            ErrorMessage = string.Empty;
            return;
        }

        OnPropertyChanged(nameof(HasError));
    }

    partial void OnStatusMessageChanged(string value)
    {
        if (IsAuthenticated && !string.IsNullOrWhiteSpace(value))
        {
            PushToast(string.Empty, value, "info");
            StatusMessage = string.Empty;
            return;
        }

        OnPropertyChanged(nameof(HasStatus));
    }

    partial void OnHeroGameChanged(StoreGameViewModel? value) => OnPropertyChanged(nameof(HasHeroGame));

    partial void OnIsGameDetailOpenChanged(bool value) => OnPropertyChanged(nameof(IsStoreCatalogVisible));

    partial void OnIsStudioDetailOpenChanged(bool value) => OnPropertyChanged(nameof(IsStoreCatalogVisible));
    partial void OnProfileErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasProfileError));
    partial void OnProfileStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasProfileStatus));
    partial void OnSecurityErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasSecurityError));
    partial void OnSecurityStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasSecurityStatus));
    partial void OnProfileIconIdChanged(int value)
    {
        var safeId = LauncherAvatarCatalog.NormalizeId(value);
        OnPropertyChanged(nameof(SelectedProfileAvatarHex));
        OnPropertyChanged(nameof(SelectedProfileAvatarBitmap));
        OnPropertyChanged(nameof(SelectedProfileAvatarName));
        foreach (var option in AvatarOptions)
        {
            option.IsSelected = option.Id == safeId;
        }
    }

    partial void OnIsUpdatingLauncherChanged(bool value) => OnPropertyChanged(nameof(IsStartupGateIndeterminate));
    partial void OnBannerThemeIdChanged(int value) => OnPropertyChanged(nameof(SelectedBannerColorHex));
}
