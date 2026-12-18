using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using ChromaticMenu.Models;
using ChromaticMenu.Native;
using ChromaticMenu.Services;
using ChromaticMenu.Shared;

namespace ChromaticMenu.ViewModels
{
    public class MainViewModel : ObservableObject
    {
        private readonly ConfigService _configService;
        private readonly SystemInfoService _systemInfoService;
        private readonly ToolLaunchService _toolLaunchService;
        private readonly PasswordService _passwordService;
        private readonly LaunchService _launchService;
        private readonly StartupService _startupService;
        private readonly FontService _fontService;
        private readonly ExportImportService _exportImportService;
        private readonly DeepFreezeService _deepFreezeService;
        private readonly UpdateService _updateService;

        private string _shopName = "PisoNet";
        private string _shopLogoPath;
        private ImageSource _shopLogoSource;
        private string _searchQuery = string.Empty;
        private TabModel _selectedTab;
        private bool _isDarkMode = true;
        private bool _isEditMode = false;
        private string _inAppMessage;
        private bool _showInAppMessage;
        private int _iconSize = 96;
        private ImageSource _wallpaperSource;
        private string _wallpaperPath;
        private bool _startWithWindows;
        private string _startupError;
        private bool _isLoadingConfig = false;

        // Settings Navigation & Appearance State
        private int _settingsPageIndex = 0;
        private string _selectedAccentColor = "#0284C7";
        private FontFamily _currentFontFamily = new FontFamily("Segoe UI");
        private string _selectedFontFamily = "Segoe UI";
        private double _fontScale = 1.0;
        private string _customBgColor;
        private string _customSurfaceColor;
        private string _customTextColor;
        private string _customAccentColor;

        // Tabs Settings State
        private TabModel _selectedSettingsTab;
        private string _addTabName = string.Empty;
        private string _addTabIcon = "folder";
        private object _iconPickerTarget;
        private TabModel _pendingDeleteTab;
        private int _pendingDeleteTabItemCount;
        private string _pendingDeleteTabName;
        private ObservableCollection<TabModel> _availableMoveTargetTabs = new ObservableCollection<TabModel>();
        private TabModel _selectedMoveTargetTab;

        // Security Settings State
        private string _securitySuccess;
        private string _securityError;

        // Backup Settings State
        private string _backupStatusMessage;
        private string _backupErrorMessage;

        // Modal & Dialog state
        private DialogType _currentDialog = DialogType.None;
        private string _modalTitle = string.Empty;
        private string _modalMessage = string.Empty;
        private string _passwordError = string.Empty;
        private string _newPasswordError = string.Empty;
        private Action _pendingUnlockAction;

        private readonly bool _runBackgroundServices;

        public SystemInfoModel SystemInfo { get; } = new SystemInfoModel();
        public ObservableCollection<TechnicalToolModel> TechnicalTools { get; } = new ObservableCollection<TechnicalToolModel>();
        public ObservableCollection<TabModel> Tabs { get; } = new ObservableCollection<TabModel>();
        public ObservableCollection<ProgramItemViewModel> AllItems { get; } = new ObservableCollection<ProgramItemViewModel>();
        public ObservableCollection<ProgramItemViewModel> FilteredItems { get; } = new ObservableCollection<ProgramItemViewModel>();

        public string ShopName
        {
            get => _shopName;
            set
            {
                if (SetProperty(ref _shopName, value))
                {
                    if (_configService.Current?.Branding != null)
                    {
                        _configService.Current.Branding.ShopName = value;
                        if (!_isLoadingConfig) SaveConfig();
                    }
                }
            }
        }

        public string ShopLogoPath
        {
            get => _shopLogoPath;
            set => SetProperty(ref _shopLogoPath, value);
        }

        public ImageSource ShopLogoSource
        {
            get => _shopLogoSource;
            set => SetProperty(ref _shopLogoSource, value);
        }

        public string WallpaperPath
        {
            get => _wallpaperPath;
            set => SetProperty(ref _wallpaperPath, value);
        }

        public bool StartWithWindows
        {
            get => _startWithWindows;
            set
            {
                if (_startWithWindows != value)
                {
                    if (_startupService.SetRunAtStartup(value, out string error))
                    {
                        _startWithWindows = value;
                        StartupError = null;
                        if (_configService.Current != null)
                        {
                            _configService.Current.StartWithWindows = value;
                            if (!_isLoadingConfig) SaveConfig();
                        }
                        OnPropertyChanged();
                    }
                    else
                    {
                        StartupError = error;
                        OnPropertyChanged();
                    }
                }
            }
        }

        public string StartupError
        {
            get => _startupError;
            set => SetProperty(ref _startupError, value);
        }

        public const int TelemetrySettingsPage = 6;

        public int SettingsPageIndex
        {
            get => _settingsPageIndex;
            set
            {
                if (SetProperty(ref _settingsPageIndex, value) && value == TelemetrySettingsPage)
                {
                    RefreshTelemetryPage();
                }
            }
        }

        public string SelectedAccentColor
        {
            get => _selectedAccentColor;
            set
            {
                if (SetProperty(ref _selectedAccentColor, value))
                {
                    if (_configService.Current?.Appearance != null)
                    {
                        _configService.Current.Appearance.Accent = value;
                        ApplyAppearance(_configService.Current.Appearance);
                        if (!_isLoadingConfig) SaveConfig();
                    }
                }
            }
        }

        public static readonly string[] AccentPalette = new[]
        {
            "#0284C7", // Sky Blue (Default)
            "#6366F1", // Indigo
            "#10B981", // Emerald
            "#F59E0B", // Amber
            "#F43F5E", // Rose
            "#A855F7", // Purple
            "#06B6D4", // Cyan
            "#EA580C"  // Orange
        };

        public FontFamily CurrentFontFamily
        {
            get => _currentFontFamily;
            set => SetProperty(ref _currentFontFamily, value);
        }

        public List<string> AvailableFontFamilies => _fontService.GetCuratedInstalledFonts();

        public string SelectedFontFamily
        {
            get => _selectedFontFamily;
            set
            {
                if (SetProperty(ref _selectedFontFamily, value))
                {
                    try
                    {
                        CurrentFontFamily = new FontFamily(value);
                    }
                    catch { }

                    if (_configService.Current?.Appearance != null)
                    {
                        _configService.Current.Appearance.FontFamily = value;
                        if (!_isLoadingConfig) SaveConfig();
                    }
                }
            }
        }

        public double FontScale
        {
            get => _fontScale;
            set
            {
                double clamped = Math.Max(0.8, Math.Min(1.4, Math.Round(value, 2)));
                if (SetProperty(ref _fontScale, clamped))
                {
                    OnPropertyChanged(nameof(FontScaleDisplay));
                    OnPropertyChanged(nameof(RootFontSize));
                    if (_configService.Current?.Appearance != null)
                    {
                        _configService.Current.Appearance.FontScale = clamped;
                        if (!_isLoadingConfig) SaveConfig();
                    }
                }
            }
        }

        public string FontScaleDisplay => $"{_fontScale:F2}x";
        public double RootFontSize => 14.0 * _fontScale;

        public bool IsDirectoryWritable => _configService.IsDirectoryWritable;
        public bool MustChangePassword =>
            _configService.Current == null ||
            _configService.Current.MustChangePassword ||
            _passwordService.IsWeakOrDefaultStoredHash(_configService.Current.PasswordHash);

        public ICommand CloseCommand { get; private set; }

        public string CustomBgColor
        {
            get => _customBgColor;
            set => SetProperty(ref _customBgColor, value);
        }

        public string CustomSurfaceColor
        {
            get => _customSurfaceColor;
            set => SetProperty(ref _customSurfaceColor, value);
        }

        public string CustomTextColor
        {
            get => _customTextColor;
            set => SetProperty(ref _customTextColor, value);
        }

        public string CustomAccentColor
        {
            get => _customAccentColor;
            set => SetProperty(ref _customAccentColor, value);
        }

        // Tabs Settings Properties
        public TabModel SelectedSettingsTab
        {
            get => _selectedSettingsTab;
            set => SetProperty(ref _selectedSettingsTab, value);
        }

        public string AddTabName
        {
            get => _addTabName;
            set => SetProperty(ref _addTabName, value);
        }

        public string AddTabIcon
        {
            get => _addTabIcon;
            set => SetProperty(ref _addTabIcon, value);
        }

        private static readonly string[] _availableTabIcons = new[]
        {
            "gamepad-2", "globe", "app-window", "graduation-cap", "layout-grid",
            "folder", "folder-plus", "play", "star", "heart",
            "flame", "zap", "music", "video", "film",
            "camera", "tv", "book", "code", "wrench",
            "coffee", "headphones", "message-square", "archive", "shield",
            "info", "pencil", "image", "sliders", "search"
        };

        public IReadOnlyList<string> AvailableTabIcons => _availableTabIcons;

        public int PendingDeleteTabItemCount
        {
            get => _pendingDeleteTabItemCount;
            set => SetProperty(ref _pendingDeleteTabItemCount, value);
        }

        public string PendingDeleteTabName
        {
            get => _pendingDeleteTabName;
            set => SetProperty(ref _pendingDeleteTabName, value);
        }

        public ObservableCollection<TabModel> AvailableMoveTargetTabs => _availableMoveTargetTabs;

        public TabModel SelectedMoveTargetTab
        {
            get => _selectedMoveTargetTab;
            set => SetProperty(ref _selectedMoveTargetTab, value);
        }

        // Security Properties
        public string SecuritySuccess
        {
            get => _securitySuccess;
            set => SetProperty(ref _securitySuccess, value);
        }

        public string SecurityError
        {
            get => _securityError;
            set => SetProperty(ref _securityError, value);
        }

        // Backup Properties
        public string BackupStatusMessage
        {
            get => _backupStatusMessage;
            set => SetProperty(ref _backupStatusMessage, value);
        }

        public string BackupErrorMessage
        {
            get => _backupErrorMessage;
            set => SetProperty(ref _backupErrorMessage, value);
        }

        // About Properties
        public string AppVersion
        {
            get
            {
                var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                return ver != null ? $"{ver.Major}.{ver.Minor}.{ver.Build}" : "1.0.0";
            }
        }
        public string TargetOs => "Windows 10 / Windows 11 (All Editions)";
        public string ConfigPath => _configService.ConfigPath;
        public string LogPath => Path.Combine(_configService.DataDirectory, "logs", "launcher.log");

        // Update & Deep Freeze State
        private bool _isCheckingForUpdates;
        private bool _isDownloadingUpdate;
        private bool _isUpdateAvailable;
        private bool _isUpdateBlockedByDeepFreeze;
        private string _updateStatusMessage = "Ready to check for updates.";
        private string _latestVersionTag = string.Empty;
        private string _latestDownloadUrl = string.Empty;
        private int _updateProgressPercent;

        public bool IsCheckingForUpdates
        {
            get => _isCheckingForUpdates;
            set => SetProperty(ref _isCheckingForUpdates, value);
        }

        public bool IsDownloadingUpdate
        {
            get => _isDownloadingUpdate;
            set
            {
                if (SetProperty(ref _isDownloadingUpdate, value))
                {
                    OnPropertyChanged(nameof(CanInstallUpdate));
                }
            }
        }

        public bool IsUpdateAvailable
        {
            get => _isUpdateAvailable;
            set
            {
                if (SetProperty(ref _isUpdateAvailable, value))
                {
                    OnPropertyChanged(nameof(CanInstallUpdate));
                }
            }
        }

        public bool IsUpdateBlockedByDeepFreeze
        {
            get => _isUpdateBlockedByDeepFreeze;
            set
            {
                if (SetProperty(ref _isUpdateBlockedByDeepFreeze, value))
                {
                    OnPropertyChanged(nameof(CanInstallUpdate));
                }
            }
        }

        public string UpdateStatusMessage
        {
            get => _updateStatusMessage;
            set => SetProperty(ref _updateStatusMessage, value);
        }

        public string LatestVersionTag
        {
            get => _latestVersionTag;
            set => SetProperty(ref _latestVersionTag, value);
        }

        public int UpdateProgressPercent
        {
            get => _updateProgressPercent;
            set => SetProperty(ref _updateProgressPercent, value);
        }

        public string DeepFreezeStatusText => _deepFreezeService.StatusDisplayName;
        public DeepFreezeState DeepFreezeState => _deepFreezeService.GetDeepFreezeState();
        public bool IsDeepFreezeFrozen => _deepFreezeService.GetDeepFreezeState() == DeepFreezeState.Frozen;
        public bool IsDeepFreezeThawed => _deepFreezeService.GetDeepFreezeState() == DeepFreezeState.Thawed;
        public bool CanSafelyUpdate => _deepFreezeService.CanSafelyUpdate;
        public bool CanInstallUpdate => _isUpdateAvailable && !_isUpdateBlockedByDeepFreeze && !_isDownloadingUpdate;

        public string SearchQuery
        {
            get => _searchQuery;
            set
            {
                if (SetProperty(ref _searchQuery, value))
                {
                    UpdateFilteredItems();
                    OnPropertyChanged(nameof(IsSearching));
                }
            }
        }

        public TabModel SelectedTab
        {
            get => _selectedTab;
            set
            {
                if (SetProperty(ref _selectedTab, value))
                {
                    UpdateFilteredItems();
                    CheckAllShortcuts();
                }
            }
        }

        public bool IsDarkMode
        {
            get => _isDarkMode;
            set
            {
                if (SetProperty(ref _isDarkMode, value))
                {
                    OnPropertyChanged(nameof(IsLightMode));
                    ApplyTheme(value);
                }
            }
        }

        public bool IsLightMode
        {
            get => !_isDarkMode;
            set => IsDarkMode = !value;
        }

        public bool IsEditMode
        {
            get => _isEditMode;
            set
            {
                if (value && MustChangePassword)
                {
                    _isEditMode = false;
                    OnPropertyChanged();
                    ForceMandatoryPasswordChange();
                    return;
                }

                if (SetProperty(ref _isEditMode, value))
                {
                    foreach (var item in AllItems)
                    {
                        item.IsEditMode = value;
                    }
                }
            }
        }

        public int IconSize
        {
            get => _iconSize;
            set
            {
                if (SetProperty(ref _iconSize, value))
                {
                    if (_configService.Current?.Appearance != null)
                    {
                        _configService.Current.Appearance.IconSize = value;
                        if (!_isLoadingConfig) SaveConfig();
                    }
                }
            }
        }

        public ImageSource WallpaperSource
        {
            get => _wallpaperSource;
            set => SetProperty(ref _wallpaperSource, value);
        }

        public bool IsSearching => !string.IsNullOrWhiteSpace(SearchQuery);
        public bool HasNoItems => FilteredItems.Count == 0;
        public string EmptyStateMessage => IsSearching ? "No programs found" : "No programs in this tab";

        private bool _isDeepFreezeInstalled;
        public bool IsDeepFreezeInstalled
        {
            get => _isDeepFreezeInstalled;
            private set => SetProperty(ref _isDeepFreezeInstalled, value);
        }

        private bool _isSessionUnlocked;
        public bool IsSessionUnlocked
        {
            get => _isSessionUnlocked;
            set
            {
                if (value && MustChangePassword)
                {
                    _isSessionUnlocked = false;
                    OnPropertyChanged();
                    return;
                }

                SetProperty(ref _isSessionUnlocked, value);
            }
        }

        public string InAppMessage
        {
            get => _inAppMessage;
            set
            {
                if (SetProperty(ref _inAppMessage, value))
                {
                    ShowInAppMessage = !string.IsNullOrEmpty(value);
                }
            }
        }

        public bool ShowInAppMessage
        {
            get => _showInAppMessage;
            set => SetProperty(ref _showInAppMessage, value);
        }

        // Dialog Properties
        public DialogType CurrentDialog
        {
            get => _currentDialog;
            set
            {
                if (SetProperty(ref _currentDialog, value))
                {
                    OnPropertyChanged(nameof(IsModalOpen));
                    OnPropertyChanged(nameof(IsPasswordDialogVisible));
                    OnPropertyChanged(nameof(IsChangePasswordDialogVisible));
                    OnPropertyChanged(nameof(IsSettingsHostVisible));
                    OnPropertyChanged(nameof(IsMessageDialogVisible));
                    OnPropertyChanged(nameof(IsConfirmDialogVisible));
                    OnPropertyChanged(nameof(IsAddWebsiteDialogVisible));
                    OnPropertyChanged(nameof(IsEditDetailsDialogVisible));
                    OnPropertyChanged(nameof(IsConfirmDeleteDialogVisible));
                    OnPropertyChanged(nameof(IsTabDeletePromptVisible));
                    OnPropertyChanged(nameof(IsIconPickerVisible));
                    OnPropertyChanged(nameof(IsRequestGameDialogVisible));
                    OnPropertyChanged(nameof(IsCompactDialogVisible));
                    OnPropertyChanged(nameof(ShowDialogDeepFreezeBanner));
                }
            }
        }

        public bool IsModalOpen => CurrentDialog != DialogType.None;
        public bool IsPasswordDialogVisible => CurrentDialog == DialogType.Password;
        public bool IsChangePasswordDialogVisible => CurrentDialog == DialogType.ChangePassword;
        public bool IsSettingsHostVisible => CurrentDialog == DialogType.SettingsHost;
        public bool IsMessageDialogVisible => CurrentDialog == DialogType.Message;
        public bool IsConfirmDialogVisible => CurrentDialog == DialogType.Confirm;
        public bool IsAddWebsiteDialogVisible => CurrentDialog == DialogType.AddWebsite;
        public bool IsEditDetailsDialogVisible => CurrentDialog == DialogType.EditDetails;
        public bool IsConfirmDeleteDialogVisible => CurrentDialog == DialogType.ConfirmDelete;
        public bool IsTabDeletePromptVisible => CurrentDialog == DialogType.TabDeletePrompt;
        public bool IsIconPickerVisible => CurrentDialog == DialogType.IconPicker;
        public bool IsRequestGameDialogVisible => CurrentDialog == DialogType.RequestGame;

        // The Deep Freeze reminder is for technicians; customers requesting a game don't need it.
        public bool ShowDialogDeepFreezeBanner => IsDeepFreezeInstalled && CurrentDialog != DialogType.RequestGame;
        public bool IsCompactDialogVisible => CurrentDialog != DialogType.None &&
                                              CurrentDialog != DialogType.SettingsHost &&
                                              CurrentDialog != DialogType.TabDeletePrompt &&
                                              CurrentDialog != DialogType.IconPicker;

        public string ModalTitle
        {
            get => _modalTitle;
            set => SetProperty(ref _modalTitle, value);
        }

        public string ModalMessage
        {
            get => _modalMessage;
            set => SetProperty(ref _modalMessage, value);
        }

        public string PasswordError
        {
            get => _passwordError;
            set => SetProperty(ref _passwordError, value);
        }

        public string NewPasswordError
        {
            get => _newPasswordError;
            set => SetProperty(ref _newPasswordError, value);
        }

        // Add Website Dialog State
        private string _websiteName = string.Empty;
        private string _websiteUrl = "https://";
        private string _websiteError = string.Empty;

        public string WebsiteName
        {
            get => _websiteName;
            set => SetProperty(ref _websiteName, value);
        }

        public string WebsiteUrl
        {
            get => _websiteUrl;
            set => SetProperty(ref _websiteUrl, value);
        }

        public string WebsiteError
        {
            get => _websiteError;
            set => SetProperty(ref _websiteError, value);
        }

        // Edit Details Dialog State
        private ProgramItemViewModel _editDetailsItem;
        private string _editItemName = string.Empty;
        private string _editItemTarget = string.Empty;
        private string _editItemArgs = string.Empty;
        private string _editItemWorkDir = string.Empty;
        private string _editDetailsError = string.Empty;

        public ProgramItemViewModel EditDetailsItem
        {
            get => _editDetailsItem;
            set => SetProperty(ref _editDetailsItem, value);
        }

        public string EditItemName
        {
            get => _editItemName;
            set => SetProperty(ref _editItemName, value);
        }

        public string EditItemTarget
        {
            get => _editItemTarget;
            set => SetProperty(ref _editItemTarget, value);
        }

        public string EditItemArgs
        {
            get => _editItemArgs;
            set => SetProperty(ref _editItemArgs, value);
        }

        public string EditItemWorkDir
        {
            get => _editItemWorkDir;
            set => SetProperty(ref _editItemWorkDir, value);
        }

        public string EditDetailsError
        {
            get => _editDetailsError;
            set => SetProperty(ref _editDetailsError, value);
        }

        // Confirm Delete Dialog State
        private List<ProgramItemViewModel> _pendingDeleteItems;
        private string _confirmDeleteMessage = string.Empty;

        public string ConfirmDeleteMessage
        {
            get => _confirmDeleteMessage;
            set => SetProperty(ref _confirmDeleteMessage, value);
        }

        // Telemetry Settings State
        private bool _telemetryEnabled = true;
        private string _telemetryUrlInput = string.Empty;
        private string _telemetryKeyInput = string.Empty;
        private string _telemetryIntervalInput = TelemetryDefaults.DefaultIntervalSeconds.ToString();
        private string _telemetrySettingsMessage;
        private string _telemetrySettingsError;
        private string _telemetryTestResult;
        private bool _telemetryTestOk;
        private bool _isTestingTelemetry;
        private string _telemetryServiceStatus = "Checking...";

        public bool TelemetryEnabled
        {
            get => _telemetryEnabled;
            set
            {
                if (SetProperty(ref _telemetryEnabled, value))
                {
                    if (_configService.Current?.Telemetry != null)
                    {
                        _configService.Current.Telemetry.Enabled = value;
                        if (!_isLoadingConfig) SaveConfig();
                    }
                    LoadTools();
                }
            }
        }

        public string TelemetryUrlInput
        {
            get => _telemetryUrlInput;
            set => SetProperty(ref _telemetryUrlInput, value);
        }

        public string TelemetryKeyInput
        {
            get => _telemetryKeyInput;
            set => SetProperty(ref _telemetryKeyInput, value);
        }

        public string TelemetryIntervalInput
        {
            get => _telemetryIntervalInput;
            set => SetProperty(ref _telemetryIntervalInput, value);
        }

        public string TelemetrySettingsMessage
        {
            get => _telemetrySettingsMessage;
            set => SetProperty(ref _telemetrySettingsMessage, value);
        }

        public string TelemetrySettingsError
        {
            get => _telemetrySettingsError;
            set => SetProperty(ref _telemetrySettingsError, value);
        }

        public string TelemetryTestResult
        {
            get => _telemetryTestResult;
            set => SetProperty(ref _telemetryTestResult, value);
        }

        public bool TelemetryTestOk
        {
            get => _telemetryTestOk;
            set => SetProperty(ref _telemetryTestOk, value);
        }

        public bool IsTestingTelemetry
        {
            get => _isTestingTelemetry;
            set => SetProperty(ref _isTestingTelemetry, value);
        }

        public string TelemetryServiceStatus
        {
            get => _telemetryServiceStatus;
            set => SetProperty(ref _telemetryServiceStatus, value);
        }

        // No project is built in; Request a Game and heartbeats need both values.
        public bool IsTelemetryConfigured => TelemetryDefaults.IsConfigured(_configService.Current?.Telemetry);
        public string TelemetryIntervalRangeText => $"{TelemetryDefaults.MinIntervalSeconds} to {TelemetryDefaults.MaxIntervalSeconds} seconds";

        // Request a Game Dialog State
        private string _gameRequestTitle = string.Empty;
        private string _gameRequestDescription = string.Empty;
        private string _gameRequestError;
        private bool _isSendingGameRequest;

        public int GameTitleMaxLength => TelemetryDefaults.GameTitleMaxLength;
        public int GameDescriptionMaxLength => TelemetryDefaults.GameDescriptionMaxLength;

        public string GameRequestTitle
        {
            get => _gameRequestTitle;
            set
            {
                if (SetProperty(ref _gameRequestTitle, value))
                {
                    OnPropertyChanged(nameof(GameTitleCounter));
                }
            }
        }

        public string GameRequestDescription
        {
            get => _gameRequestDescription;
            set
            {
                if (SetProperty(ref _gameRequestDescription, value))
                {
                    OnPropertyChanged(nameof(GameDescriptionCounter));
                }
            }
        }

        public string GameTitleCounter => $"{(_gameRequestTitle ?? string.Empty).Length}/{TelemetryDefaults.GameTitleMaxLength}";
        public string GameDescriptionCounter => $"{(_gameRequestDescription ?? string.Empty).Length}/{TelemetryDefaults.GameDescriptionMaxLength}";

        public string GameRequestError
        {
            get => _gameRequestError;
            set => SetProperty(ref _gameRequestError, value);
        }

        public bool IsSendingGameRequest
        {
            get => _isSendingGameRequest;
            set => SetProperty(ref _isSendingGameRequest, value);
        }

        // Commands
        public RelayCommand ToggleThemeCommand { get; }
        public RelayCommand ToggleSessionLockCommand { get; }
        public RelayCommand DismissMessageCommand { get; }
        public RelayCommand ClearSearchCommand { get; }
        public RelayCommand LaunchToolCommand { get; }
        public RelayCommand RequestSettingsCommand { get; }
        public RelayCommand RequestThemeCommand { get; }
        public RelayCommand RequestFontCommand { get; }
        public RelayCommand RequestEditModeCommand { get; }
        public RelayCommand ExitEditModeCommand { get; }
        public RelayCommand CloseModalCommand { get; }
        public RelayCommand SelectTabCommand { get; }
        public RelayCommand LaunchItemCommand { get; }
        public RelayCommand RunAsAdminCommand { get; }
        public RelayCommand OpenFileLocationCommand { get; }
        public RelayCommand ShowPropertiesCommand { get; }

        public RelayCommand AddProgramCommand { get; }
        public RelayCommand AddWebsiteCommand { get; }
        public RelayCommand AddFolderCommand { get; }
        public RelayCommand SubmitAddWebsiteCommand { get; }
        public RelayCommand SubmitEditDetailsCommand { get; }
        public RelayCommand BrowseTargetCommand { get; }
        public RelayCommand BrowseWorkDirCommand { get; }
        public RelayCommand SubmitConfirmDeleteCommand { get; }

        // Settings Commands
        public RelayCommand SelectSettingsPageCommand { get; }
        public RelayCommand OpenGithubCommand { get; }
        public RelayCommand BrowseLogoCommand { get; }
        public RelayCommand ClearLogoCommand { get; }
        public RelayCommand SelectAccentColorCommand { get; }
        public RelayCommand ApplyCustomColorsCommand { get; }
        public RelayCommand ResetAppearanceDefaultsCommand { get; }
        public RelayCommand BrowseWallpaperCommand { get; }
        public RelayCommand ClearWallpaperCommand { get; }
        public RelayCommand ResetFontScaleCommand { get; }
        public RelayCommand MoveTabUpCommand { get; }
        public RelayCommand MoveTabDownCommand { get; }
        public RelayCommand AddTabCommand { get; }
        public RelayCommand DeleteTabCommand { get; }
        public RelayCommand OpenTabIconPickerCommand { get; }
        public RelayCommand SelectTabIconCommand { get; }
        public RelayCommand SubmitDeleteTabMoveCommand { get; }
        public RelayCommand SubmitDeleteTabAllCommand { get; }
        public RelayCommand ExportBackupCommand { get; }
        public RelayCommand ImportBackupCommand { get; }
        public RelayCommand OpenConfigFolderCommand { get; }
        public RelayCommand OpenLogFolderCommand { get; }
        public RelayCommand CheckForUpdatesCommand { get; }
        public RelayCommand ApplyUpdateCommand { get; }
        public RelayCommand ApplyTelemetrySettingsCommand { get; }
        public RelayCommand ClearTelemetryProjectCommand { get; }
        public RelayCommand TestTelemetryConnectionCommand { get; }
        public RelayCommand RefreshTelemetryStatusCommand { get; }
        public RelayCommand SubmitGameRequestCommand { get; }

        public Action OnFocusPasswordInput { get; set; }
        public Action OnFocusNewPasswordInput { get; set; }
        public static Func<List<ProgramItemViewModel>> GetSelectedItems { get; set; }

        public MainViewModel()
            : this(ConfigService.Instance, PasswordService.Instance, true)
        {
        }

        internal MainViewModel(ConfigService configService, PasswordService passwordService, bool runBackgroundServices = false)
        {
            _configService = configService ?? throw new ArgumentNullException(nameof(configService));
            _passwordService = passwordService ?? throw new ArgumentNullException(nameof(passwordService));
            _runBackgroundServices = runBackgroundServices;

            if (_runBackgroundServices)
            {
                _systemInfoService = SystemInfoService.Instance;
                _toolLaunchService = ToolLaunchService.Instance;
                _launchService = LaunchService.Instance;
                _startupService = StartupService.Instance;
                _fontService = FontService.Instance;
                _exportImportService = ExportImportService.Instance;
                _deepFreezeService = DeepFreezeService.Instance;
                _updateService = UpdateService.Instance;
                _isDeepFreezeInstalled = _deepFreezeService.IsDeepFreezeInstalled();
            }

            CheckForUpdatesCommand = new RelayCommand(async () => await CheckForUpdatesAsync());
            ApplyUpdateCommand = new RelayCommand(async () => await ApplyUpdateAsync());
            ApplyTelemetrySettingsCommand = new RelayCommand(ApplyTelemetrySettings);
            ClearTelemetryProjectCommand = new RelayCommand(ClearTelemetryProject);
            TestTelemetryConnectionCommand = new RelayCommand(async () => await TestTelemetryConnectionAsync());
            RefreshTelemetryStatusCommand = new RelayCommand(RefreshTelemetryPage);
            SubmitGameRequestCommand = new RelayCommand(async () => await SubmitGameRequestAsync());

            ToggleSessionLockCommand = new RelayCommand(() =>
            {
                if (IsSessionUnlocked)
                {
                    IsSessionUnlocked = false;
                    if (IsEditMode)
                    {
                        IsEditMode = false;
                    }
                }
                else
                {
                    RequestUnlock(() => { /* Session is unlocked now */ });
                }
            });

            ProgramItemViewModel.OnLaunchError = msg => ShowMessage(msg);
            ProgramItemViewModel.OnItemModified = SaveConfig;
            ProgramItemViewModel.OnRequestEditDetails = OpenEditDetailsDialog;
            ProgramItemViewModel.OnRequestRemove = item =>
            {
                var selected = GetSelectedItems?.Invoke();
                if (selected != null && selected.Contains(item) && selected.Count > 1)
                {
                    PromptRemoveItems(selected);
                }
                else
                {
                    PromptRemoveItems(new[] { item });
                }
            };
            ProgramItemViewModel.OnRequestMoveToTab = (item, tabId) =>
            {
                var selected = GetSelectedItems?.Invoke();
                if (selected != null && selected.Contains(item) && selected.Count > 1)
                {
                    MoveItemsToTab(selected, tabId);
                }
                else
                {
                    MoveItemsToTab(new[] { item }, tabId);
                }
            };

            ToggleThemeCommand = new RelayCommand(() => IsDarkMode = !IsDarkMode);
            DismissMessageCommand = new RelayCommand(() => InAppMessage = null);
            ClearSearchCommand = new RelayCommand(() => SearchQuery = string.Empty);

            LaunchToolCommand = new RelayCommand(param =>
            {
                if (param is TechnicalToolModel tool)
                {
                    if (tool.Action == ToolAction.RequestGame)
                    {
                        OpenRequestGameDialog();
                    }
                    else if (!_toolLaunchService.LaunchTool(tool, out string error))
                    {
                        ShowMessage(error);
                    }
                }
            });

            RequestSettingsCommand = new RelayCommand(() => RequestUnlock(() => OpenSettings(0)));
            RequestThemeCommand = new RelayCommand(() => RequestUnlock(() => OpenSettings(1)));
            RequestFontCommand = new RelayCommand(() => RequestUnlock(() => OpenSettings(1)));
            RequestEditModeCommand = new RelayCommand(() =>
            {
                if (IsEditMode)
                {
                    IsEditMode = false;
                }
                else
                {
                    RequestUnlock(() => IsEditMode = true);
                }
            });

            ExitEditModeCommand = new RelayCommand(() => IsEditMode = false);
            CloseModalCommand = new RelayCommand(CloseModal);

            SelectTabCommand = new RelayCommand(param =>
            {
                if (param is TabModel tab)
                {
                    SelectedTab = tab;
                }
            });

            LaunchItemCommand = new RelayCommand(param =>
            {
                if (param is ProgramItemViewModel item)
                {
                    if (!_launchService.LaunchItem(item, out string error))
                    {
                        ShowMessage(error);
                    }
                }
            });

            RunAsAdminCommand = new RelayCommand(param =>
            {
                if (param is ProgramItemViewModel item)
                {
                    if (!_launchService.RunAsAdmin(item, out string error))
                    {
                        ShowMessage(error);
                    }
                }
            });

            OpenFileLocationCommand = new RelayCommand(param =>
            {
                if (param is ProgramItemViewModel item)
                {
                    if (!_launchService.OpenFileLocation(item, out string error))
                    {
                        ShowMessage(error);
                    }
                }
            });

            ShowPropertiesCommand = new RelayCommand(param =>
            {
                if (param is ProgramItemViewModel item)
                {
                    if (!_launchService.ShowProperties(item, out string error))
                    {
                        ShowMessage(error);
                    }
                }
            });

            AddProgramCommand = new RelayCommand(() =>
            {
                var ofd = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Add Program",
                    Filter = "Programs (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|All Files (*.*)|*.*",
                    Multiselect = true
                };
                if (ofd.ShowDialog() == true)
                {
                    HandleDropFiles(ofd.FileNames);
                }
            });

            AddWebsiteCommand = new RelayCommand(() =>
            {
                WebsiteName = string.Empty;
                WebsiteUrl = "https://";
                WebsiteError = string.Empty;
                ModalTitle = "Add Website";
                CurrentDialog = DialogType.AddWebsite;
            });

            AddFolderCommand = new RelayCommand(() =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog())
                {
                    fbd.Description = "Select Folder to Add";
                    fbd.ShowNewFolderButton = false;
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(fbd.SelectedPath))
                    {
                        HandleDropFiles(new[] { fbd.SelectedPath });
                    }
                }
            });

            SubmitAddWebsiteCommand = new RelayCommand(() =>
            {
                string url = (WebsiteUrl ?? string.Empty).Trim();
                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    WebsiteError = "URL must start with http:// or https://";
                    return;
                }

                string name = (WebsiteName ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(name))
                {
                    name = url;
                }

                int nextOrder = AllItems.Where(i => i.TabId == SelectedTab.Id).Select(i => i.Order).DefaultIfEmpty(-1).Max() + 1;
                var model = new ProgramItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    TabId = SelectedTab.Id,
                    Order = nextOrder,
                    Name = name,
                    Kind = "url",
                    Target = url,
                    Arguments = string.Empty,
                    WorkingDirectory = string.Empty,
                    Icon = new IconConfig { Source = "auto", Path = null, Index = 0 }
                };

                var vm = new ProgramItemViewModel(model, SelectedTab.Name);
                vm.IsEditMode = IsEditMode;
                AllItems.Add(vm);
                UpdateFilteredItems();
                SaveConfig();
                CloseModal();
            });

            SubmitEditDetailsCommand = new RelayCommand(() =>
            {
                if (EditDetailsItem == null) return;

                string newName = (EditItemName ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(newName))
                {
                    EditDetailsError = "Name cannot be empty.";
                    return;
                }

                EditDetailsItem.Name = newName;
                EditDetailsItem.Model.Target = PathHelper.CollapsePath(EditItemTarget);
                EditDetailsItem.Model.Arguments = (EditItemArgs ?? string.Empty).Trim();
                EditDetailsItem.Model.WorkingDirectory = PathHelper.CollapsePath(EditItemWorkDir);

                EditDetailsItem.CheckTargetExists();
                EditDetailsItem.LoadIcon(256);

                SaveConfig();
                CloseModal();
            });

            BrowseTargetCommand = new RelayCommand(() =>
            {
                var ofd = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Select Target File",
                    Filter = "Programs (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|All Files (*.*)|*.*"
                };
                if (ofd.ShowDialog() == true)
                {
                    EditItemTarget = ofd.FileName;
                    if (string.IsNullOrEmpty(EditItemWorkDir))
                    {
                        EditItemWorkDir = Path.GetDirectoryName(ofd.FileName);
                    }
                }
            });

            BrowseWorkDirCommand = new RelayCommand(() =>
            {
                using (var fbd = new System.Windows.Forms.FolderBrowserDialog())
                {
                    fbd.Description = "Select Working Directory";
                    fbd.ShowNewFolderButton = false;
                    if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        EditItemWorkDir = fbd.SelectedPath;
                    }
                }
            });

            SubmitConfirmDeleteCommand = new RelayCommand(SubmitConfirmDelete);

            SelectSettingsPageCommand = new RelayCommand(param =>
            {
                if (param is int idx) SettingsPageIndex = idx;
                else if (param is string s && int.TryParse(s, out int parsed)) SettingsPageIndex = parsed;
            });

            BrowseLogoCommand = new RelayCommand(BrowseLogo);
            ClearLogoCommand = new RelayCommand(ClearLogo);

            SelectAccentColorCommand = new RelayCommand(param =>
            {
                if (param is string hex)
                {
                    SelectedAccentColor = hex;
                    if (_configService.Current?.Appearance != null)
                    {
                        _configService.Current.Appearance.Accent = hex;
                        ApplyAppearance(_configService.Current.Appearance);
                        SaveConfig();
                    }
                }
            });

            ApplyCustomColorsCommand = new RelayCommand(ApplyCustomColors);
            ResetAppearanceDefaultsCommand = new RelayCommand(ResetAppearanceDefaults);
            BrowseWallpaperCommand = new RelayCommand(BrowseWallpaper);
            ClearWallpaperCommand = new RelayCommand(ClearWallpaper);
            ResetFontScaleCommand = new RelayCommand(() => FontScale = 1.0);
            OpenGithubCommand = new RelayCommand(() =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/HanazonoArchive") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    LoggerService.Instance.Warn($"Failed to open GitHub profile: {ex.Message}");
                }
            });

            MoveTabUpCommand = new RelayCommand(param => MoveTabUp(param as TabModel ?? SelectedSettingsTab));
            MoveTabDownCommand = new RelayCommand(param => MoveTabDown(param as TabModel ?? SelectedSettingsTab));
            AddTabCommand = new RelayCommand(AddTab);
            DeleteTabCommand = new RelayCommand(param => PromptDeleteTab(param as TabModel ?? SelectedSettingsTab));
            OpenTabIconPickerCommand = new RelayCommand(param => OpenTabIconPicker(param ?? SelectedSettingsTab));
            SelectTabIconCommand = new RelayCommand(param => SelectTabIcon(param as string));
            SubmitDeleteTabMoveCommand = new RelayCommand(SubmitDeleteTabMove);
            SubmitDeleteTabAllCommand = new RelayCommand(SubmitDeleteTabAll);

            ExportBackupCommand = new RelayCommand(ExportBackup);
            ImportBackupCommand = new RelayCommand(ImportBackup);
            OpenConfigFolderCommand = new RelayCommand(OpenConfigFolder);
            OpenLogFolderCommand = new RelayCommand(OpenLogFolder);

            _isLoadingConfig = true;
            try
            {
                LoadConfig();
                if (_runBackgroundServices)
                {
                    LoadTools();
                    LoadItems();
                }
            }
            finally
            {
                _isLoadingConfig = false;
            }

            if (_runBackgroundServices)
            {
                StartSystemInfoMonitoring();

                var reporter = TelemetryReporterService.Instance;
                reporter.UpdateMenuItems(_configService.Current?.Items ?? new List<ProgramItem>());
                reporter.Start();
                // The service may have started before this user logged in; make sure it
                // has the current Start with Windows and telemetry state.
                reporter.RequestReload();
            }
        }

        private void LoadTools()
        {
            if (_toolLaunchService == null) return;
            TechnicalTools.Clear();
            foreach (var tool in _toolLaunchService.GetDefaultTools())
            {
                TechnicalTools.Add(tool);
            }
            // Requests go to Supabase, so the tool is hidden when telemetry is off
            // or no Supabase project is configured on this PC.
            if (_telemetryEnabled && IsTelemetryConfigured)
            {
                TechnicalTools.Add(ToolLaunchService.RequestGameTool);
            }
        }

        private void LoadConfig()
        {
            _isLoadingConfig = true;
            try
            {
                IsSessionUnlocked = false;
                IsEditMode = false;

                var config = _configService.Load();

                ShopName = config.Branding?.ShopName ?? "PisoNet";
                ShopLogoPath = config.Branding?.Logo;
                if (_runBackgroundServices)
                {
                    LoadShopLogo(ShopLogoPath);
                }

                IsDarkMode = (config.Appearance?.Theme ?? "dark").Equals("dark", StringComparison.OrdinalIgnoreCase);
                IconSize = config.Appearance?.IconSize > 0 ? config.Appearance.IconSize : 96;

                if (_runBackgroundServices && _startupService != null)
                {
                    _startWithWindows = _startupService.IsRunAtStartup();
                    OnPropertyChanged(nameof(StartWithWindows));

                    // The service cannot read this user's HKCU Run key, so it relies on
                    // config.startWithWindows; keep it matching the real registry state.
                    if (config.StartWithWindows != _startWithWindows)
                    {
                        config.StartWithWindows = _startWithWindows;
                        _configService.Save(config);
                    }
                }
                else
                {
                    _startWithWindows = config.StartWithWindows;
                    OnPropertyChanged(nameof(StartWithWindows));
                }

                LoadTelemetryInputs(config.Telemetry);

                SelectedAccentColor = config.Appearance?.Accent ?? "#0284C7";
                SelectedFontFamily = config.Appearance?.FontFamily ?? "Segoe UI";
                FontScale = config.Appearance?.FontScale > 0 ? config.Appearance.FontScale : 1.0;

                if (config.Appearance?.CustomColors != null)
                {
                    CustomBgColor = config.Appearance.CustomColors.Background;
                    CustomSurfaceColor = config.Appearance.CustomColors.Surface;
                    CustomTextColor = config.Appearance.CustomColors.Text;
                    CustomAccentColor = config.Appearance.CustomColors.Accent ?? config.Appearance.Accent;
                }

                Tabs.Clear();
                if (config.Tabs != null && config.Tabs.Count > 0)
                {
                    foreach (var tab in config.Tabs)
                    {
                        Tabs.Add(tab);
                    }
                }
                else
                {
                    var defaultTabs = AppConfig.CreateDefault().Tabs;
                    foreach (var tab in defaultTabs)
                    {
                        Tabs.Add(tab);
                    }
                }

                SelectedTab = Tabs.FirstOrDefault();
                SelectedSettingsTab = Tabs.FirstOrDefault();
                ProgramItemViewModel.AllTabs = Tabs;

                // Wallpaper
                WallpaperPath = config.Branding?.Wallpaper;
                if (_runBackgroundServices)
                {
                    LoadWallpaper(WallpaperPath);
                }

                // Apply live appearance tokens
                ApplyAppearance(config.Appearance);

                CloseCommand = new RelayCommand(() => System.Windows.Application.Current?.MainWindow?.Close());

                OnPropertyChanged(nameof(MustChangePassword));

                // First-time setup or weak/unset password: require setting a new password immediately
                if (MustChangePassword)
                {
                    ForceMandatoryPasswordChange();
                }
            }
            finally
            {
                _isLoadingConfig = false;
            }
        }

        public void LoadItems()
        {
            AllItems.Clear();
            var config = _configService.Current;
            if (config?.Items != null)
            {
                foreach (var item in config.Items)
                {
                    string tabName = Tabs.FirstOrDefault(t => t.Id == item.TabId)?.Name ?? string.Empty;
                    var vm = new ProgramItemViewModel(item, tabName);
                    vm.IsEditMode = IsEditMode;
                    AllItems.Add(vm);
                }
            }

            UpdateFilteredItems();
        }

        public void UpdateFilteredItems()
        {
            FilteredItems.Clear();

            if (IsSearching)
            {
                string query = SearchQuery.Trim();
                var matches = AllItems
                    .Where(i => i.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(i => i.TabId)
                    .ThenBy(i => i.Order);

                foreach (var match in matches)
                {
                    FilteredItems.Add(match);
                }
            }
            else if (SelectedTab != null)
            {
                var tabItems = AllItems
                    .Where(i => i.TabId == SelectedTab.Id)
                    .OrderBy(i => i.Order);

                foreach (var item in tabItems)
                {
                    FilteredItems.Add(item);
                }
            }

            OnPropertyChanged(nameof(HasNoItems));
            OnPropertyChanged(nameof(EmptyStateMessage));
        }

        public void CheckAllShortcuts()
        {
            foreach (var item in AllItems)
            {
                item.CheckTargetExists();
            }
        }

        private void LoadWallpaper(string wallpaperPath)
        {
            if (string.IsNullOrWhiteSpace(wallpaperPath))
            {
                WallpaperSource = null;
                return;
            }

            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(wallpaperPath);
                if (!Path.IsPathRooted(expanded))
                {
                    expanded = Path.Combine(_configService.DataDirectory, expanded);
                }

                if (File.Exists(expanded))
                {
                    byte[] bytes = File.ReadAllBytes(expanded);
                    using (var ms = new MemoryStream(bytes))
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;

                        // SPEC section 13: Decode wallpaper at actual screen size to conserve memory
                        // on low-spec PCs (e.g. 1366x768) instead of always decoding at 1920+.
                        int screenWidth = 1920;
                        try
                        {
                            int actualWidth = (int)SystemParameters.PrimaryScreenWidth;
                            if (actualWidth > 0) screenWidth = actualWidth;
                        }
                        catch { }
                        bmp.DecodePixelWidth = screenWidth;

                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        WallpaperSource = bmp;
                    }
                }
                else
                {
                    WallpaperSource = null;
                }
            }
            catch (Exception ex)
            {
                LoggerService.Instance.Warn($"Failed to load wallpaper: {ex.Message}");
                WallpaperSource = null;
            }
        }

        private void LoadShopLogo(string logoPath)
        {
            if (string.IsNullOrWhiteSpace(logoPath))
            {
                ShopLogoSource = null;
                return;
            }

            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(logoPath);
                if (!Path.IsPathRooted(expanded))
                {
                    expanded = Path.Combine(_configService.DataDirectory, expanded);
                }

                if (File.Exists(expanded))
                {
                    if (expanded.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            using (var ico = new System.Drawing.Icon(expanded, 256, 256))
                            using (var bmp = ico.ToBitmap())
                            {
                                var hBitmap = bmp.GetHbitmap();
                                try
                                {
                                    var bs = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                                        hBitmap,
                                        IntPtr.Zero,
                                        Int32Rect.Empty,
                                        BitmapSizeOptions.FromEmptyOptions());
                                    bs.Freeze();
                                    ShopLogoSource = bs;
                                    return;
                                }
                                finally
                                {
                                    NativeMethods.DeleteObject(hBitmap);
                                }
                            }
                        }
                        catch { }
                    }

                    byte[] bytes = File.ReadAllBytes(expanded);
                    using (var ms = new MemoryStream(bytes))
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        ShopLogoSource = bmp;
                    }
                }
                else
                {
                    ShopLogoSource = null;
                }
            }
            catch (Exception ex)
            {
                LoggerService.Instance.Warn($"Failed to load shop logo: {ex.Message}");
                ShopLogoSource = null;
            }
        }

        #region Password & Unlock Flow

        private void ForceMandatoryPasswordChange(string title = "First-Time Setup: Set Administrator Password")
        {
            IsSessionUnlocked = false;
            if (_isEditMode)
            {
                _isEditMode = false;
                OnPropertyChanged(nameof(IsEditMode));
            }
            if (_configService.Current != null && !_configService.Current.MustChangePassword)
            {
                _configService.Current.MustChangePassword = true;
            }
            OnPropertyChanged(nameof(MustChangePassword));
            NewPasswordError = string.Empty;
            ModalTitle = title;
            CurrentDialog = DialogType.ChangePassword;
            OnFocusNewPasswordInput?.Invoke();
        }

        public void RequestUnlock(Action onUnlocked)
        {
            if (MustChangePassword)
            {
                _pendingUnlockAction = onUnlocked;
                ForceMandatoryPasswordChange();
                return;
            }

            if (IsSessionUnlocked)
            {
                onUnlocked?.Invoke();
                return;
            }

            _pendingUnlockAction = onUnlocked;
            PasswordError = string.Empty;
            ModalTitle = "Authentication Required";
            CurrentDialog = DialogType.Password;
            OnFocusPasswordInput?.Invoke();
        }

        public void ProcessPassword(string password)
        {
            var config = _configService.Current;
            string storedHash = config?.PasswordHash;

            if (MustChangePassword && string.IsNullOrWhiteSpace(storedHash) && !_passwordService.IsRecoveryPassword(password))
            {
                ForceMandatoryPasswordChange("Change Password Required");
                return;
            }

            if (_passwordService.VerifyPassword(password, storedHash))
            {
                PasswordError = string.Empty;

                bool isRecovery = _passwordService.IsRecoveryPassword(password);
                bool isWeakOrDefault = _passwordService.IsDisallowedPassword(password)
                    || _passwordService.IsWeakOrDefaultStoredHash(storedHash);

                if (MustChangePassword || isRecovery || isWeakOrDefault)
                {
                    if (config != null && !config.MustChangePassword)
                    {
                        config.MustChangePassword = true;
                        _configService.Save(config);
                    }
                    ForceMandatoryPasswordChange("Change Password Required");
                    return;
                }

                if (config != null && _passwordService.NeedsRehash(storedHash))
                {
                    config.PasswordHash = _passwordService.ComputeHash(password);
                    _configService.Save(config);
                    LoggerService.Instance.Info("Upgraded administrator password hash to PBKDF2.");
                }

                IsSessionUnlocked = true;
                var action = _pendingUnlockAction;
                _pendingUnlockAction = null;
                CloseModal();
                action?.Invoke();
            }
            else
            {
                PasswordError = "Incorrect password. Please try again.";
            }
        }

        public void ProcessNewPassword(string newPassword, string confirmPassword)
        {
            if (!_passwordService.ValidateNewPassword(newPassword, confirmPassword, out string validationError))
            {
                NewPasswordError = validationError;
                return;
            }

            // Save new salted PBKDF2 password hash atomically
            string newHash = _passwordService.ComputeHash(newPassword);
            if (_configService.Current != null)
            {
                string previousHash = _configService.Current.PasswordHash;
                bool previousMustChange = _configService.Current.MustChangePassword;

                _configService.Current.PasswordHash = newHash;
                _configService.Current.MustChangePassword = false;
                if (!_configService.Save(_configService.Current))
                {
                    _configService.Current.PasswordHash = previousHash;
                    _configService.Current.MustChangePassword = previousMustChange;
                    OnPropertyChanged(nameof(MustChangePassword));
                    NewPasswordError = "Failed to save administrator password to disk. Please verify file permissions.";
                    return;
                }
                LoggerService.Instance.Info("Password successfully changed.");
                OnPropertyChanged(nameof(MustChangePassword));
            }

            IsSessionUnlocked = true;
            var action = _pendingUnlockAction;
            _pendingUnlockAction = null;
            CloseModal();
            action?.Invoke();
        }

        public void OpenSettings(int pageIndex)
        {
            if (MustChangePassword)
            {
                ForceMandatoryPasswordChange();
                return;
            }

            SettingsPageIndex = Math.Max(0, Math.Min(TelemetrySettingsPage, pageIndex));
            ModalTitle = "Settings";
            CurrentDialog = DialogType.SettingsHost;
        }

        public void CloseModal()
        {
            if (MustChangePassword)
            {
                if (CurrentDialog != DialogType.ChangePassword)
                {
                    ForceMandatoryPasswordChange();
                }
                else
                {
                    NewPasswordError = "You must set an administrator password before continuing.";
                }
                return;
            }

            if (CurrentDialog == DialogType.IconPicker)
            {
                _iconPickerTarget = null;
                OpenSettings(2);
                return;
            }

            if (CurrentDialog == DialogType.TabDeletePrompt)
            {
                _pendingDeleteTab = null;
                OpenSettings(2);
                return;
            }

            CurrentDialog = DialogType.None;
            GameRequestError = null;
            PasswordError = string.Empty;
            NewPasswordError = string.Empty;
            WebsiteError = string.Empty;
            EditDetailsError = string.Empty;
            _pendingDeleteItems = null;
            _pendingDeleteTab = null;
            _iconPickerTarget = null;
            _pendingUnlockAction = null;
        }
        #endregion

        #region Edit Mode Operations (Reorder, Move, Drop, Remove, Save)

        public void SaveConfig()
        {
            if (_isLoadingConfig) return;

            var config = _configService.Current ?? _configService.Load();
            if (config != null)
            {
                config.Items = AllItems.Select(i => i.Model).ToList();
                config.Tabs = Tabs.ToList();
                if (config.Branding != null)
                {
                    config.Branding.ShopName = ShopName;
                }
                _configService.Save(config);

                var reporter = TelemetryReporterService.Instance;
                reporter.UpdateMenuItems(config.Items);
                reporter.RequestReload();
            }
        }

        public void OpenEditDetailsDialog(ProgramItemViewModel item)
        {
            if (item == null) return;
            EditDetailsItem = item;
            EditItemName = item.Name;
            EditItemTarget = PathHelper.ExpandPath(item.Target);
            EditItemArgs = item.Arguments ?? string.Empty;
            EditItemWorkDir = PathHelper.ExpandPath(item.WorkingDirectory);
            EditDetailsError = string.Empty;

            ModalTitle = "Edit Details";
            CurrentDialog = DialogType.EditDetails;
        }

        public void PromptRemoveItems(IEnumerable<ProgramItemViewModel> items)
        {
            if (items == null) return;
            var list = items.ToList();
            if (list.Count == 0) return;

            _pendingDeleteItems = list;
            if (list.Count == 1)
            {
                ConfirmDeleteMessage = $"Are you sure you want to remove '{list[0].Name}'?";
            }
            else
            {
                ConfirmDeleteMessage = $"Are you sure you want to remove these {list.Count} programs?";
            }

            ModalTitle = "Confirm Removal";
            CurrentDialog = DialogType.ConfirmDelete;
        }

        public void SubmitConfirmDelete()
        {
            if (_pendingDeleteItems != null && _pendingDeleteItems.Count > 0)
            {
                foreach (var item in _pendingDeleteItems)
                {
                    AllItems.Remove(item);
                    try
                    {
                        string iconPath = Path.Combine(_configService.AssetsDirectory, "icons", $"{item.Id}.png");
                        if (File.Exists(iconPath))
                        {
                            File.Delete(iconPath);
                        }
                    }
                    catch { }
                }

                _pendingDeleteItems = null;
                UpdateFilteredItems();
                SaveConfig();
            }

            CloseModal();
        }

        public void ReorderItem(ProgramItemViewModel source, int targetIndex)
        {
            if (source == null || SelectedTab == null) return;

            var currentTabItems = AllItems.Where(i => i.TabId == SelectedTab.Id).OrderBy(i => i.Order).ToList();
            int oldIndex = currentTabItems.IndexOf(source);
            if (oldIndex < 0) return;

            targetIndex = Math.Max(0, Math.Min(targetIndex, currentTabItems.Count - 1));
            if (oldIndex == targetIndex) return;

            currentTabItems.RemoveAt(oldIndex);
            currentTabItems.Insert(targetIndex, source);

            for (int i = 0; i < currentTabItems.Count; i++)
            {
                currentTabItems[i].Order = i;
            }

            UpdateFilteredItems();
            SaveConfig();
        }

        public void MoveItemsToTab(IEnumerable<ProgramItemViewModel> items, string targetTabId)
        {
            if (items == null || string.IsNullOrEmpty(targetTabId)) return;
            var targetTab = Tabs.FirstOrDefault(t => t.Id == targetTabId);
            if (targetTab == null) return;

            int nextOrder = AllItems.Where(i => i.TabId == targetTabId).Select(i => i.Order).DefaultIfEmpty(-1).Max() + 1;

            foreach (var item in items)
            {
                item.TabId = targetTabId;
                item.TabName = targetTab.Name;
                item.Order = nextOrder++;
            }

            UpdateFilteredItems();
            SaveConfig();
        }

        public void HandleDropFiles(string[] filePaths)
        {
            if (SelectedTab == null && Tabs.Count > 0)
            {
                SelectedTab = Tabs.FirstOrDefault();
            }

            if (filePaths == null || filePaths.Length == 0 || SelectedTab == null) return;

            var invalidFiles = new List<string>();
            var addedItems = new List<ProgramItemViewModel>();

            foreach (var rawPath in filePaths)
            {
                string path = rawPath?.Trim();
                if (string.IsNullOrEmpty(path)) continue;

                bool isDir = Directory.Exists(path);
                bool isFile = File.Exists(path);

                if (!isDir && !isFile)
                {
                    invalidFiles.Add($"{path} (File or directory not found)");
                    continue;
                }

                string ext = isDir ? string.Empty : Path.GetExtension(path).ToLowerInvariant();
                string kind;

                if (isDir)
                {
                    kind = "folder";
                }
                else if (ext == ".exe")
                {
                    kind = "exe";
                }
                else if (ext == ".lnk")
                {
                    kind = "lnk";
                }
                else if (ext == ".bat")
                {
                    kind = "bat";
                }
                else if (ext == ".cmd")
                {
                    kind = "cmd";
                }
                else if (ext == ".url")
                {
                    kind = "url";
                }
                else
                {
                    invalidFiles.Add($"{Path.GetFileName(path)} (Unsupported file type '{ext}')");
                    continue;
                }

                string id = Guid.NewGuid().ToString("N");
                string name;
                string target = PathHelper.CollapsePath(path);
                string workDir = isDir ? string.Empty : PathHelper.CollapsePath(Path.GetDirectoryName(path) ?? string.Empty);

                if (isDir)
                {
                    name = new DirectoryInfo(path).Name;
                }
                else if (kind == "url")
                {
                    name = Path.GetFileNameWithoutExtension(path);
                    try
                    {
                        var lines = File.ReadAllLines(path);
                        foreach (var line in lines)
                        {
                            if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                            {
                                target = line.Substring(4).Trim();
                                break;
                            }
                        }
                    }
                    catch { }
                }
                else
                {
                    name = Path.GetFileNameWithoutExtension(path);
                }

                int nextOrder = AllItems.Where(i => i.TabId == SelectedTab.Id).Select(i => i.Order).DefaultIfEmpty(-1).Max() + 1;

                var model = new ProgramItem
                {
                    Id = id,
                    TabId = SelectedTab.Id,
                    Order = nextOrder,
                    Name = name,
                    Kind = kind,
                    Target = target,
                    Arguments = string.Empty,
                    WorkingDirectory = workDir,
                    Icon = new IconConfig { Source = "auto", Path = null, Index = 0 }
                };

                var vm = new ProgramItemViewModel(model, SelectedTab.Name);
                vm.IsEditMode = IsEditMode;
                AllItems.Add(vm);
                addedItems.Add(vm);
            }

            if (addedItems.Count > 0)
            {
                UpdateFilteredItems();
                SaveConfig();
            }

            if (invalidFiles.Count > 0)
            {
                string msg = "The following items could not be added:\n• " + string.Join("\n• ", invalidFiles) +
                             "\n\nSupported types: .exe, .lnk, .bat, .cmd, .url, and folders.";
                ShowMessage(msg);
            }
        }

        #endregion

        #region System Info & Theme

        private void StartSystemInfoMonitoring()
        {
            _systemInfoService.StartMonitoring(snapshot =>
            {
                if (Application.Current == null) return;

                Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    SystemInfo.ComputerName = snapshot.ComputerName;
                    SystemInfo.CpuName = snapshot.CpuName;
                    SystemInfo.OsVersion = snapshot.OsVersion;
                    SystemInfo.CoresAndThreads = snapshot.CoresAndThreads;
                    SystemInfo.RamDisplay = snapshot.RamDisplay;
                    SystemInfo.NetworkName = snapshot.NetworkName;
                    SystemInfo.NetworkThroughput = snapshot.NetworkThroughput;

                    SystemInfo.Disks.Clear();
                    foreach (var disk in snapshot.Disks)
                    {
                        SystemInfo.Disks.Add(disk);
                    }

                    SystemInfo.Gpus.Clear();
                    foreach (var gpu in snapshot.Gpus)
                    {
                        SystemInfo.Gpus.Add(gpu);
                    }
                });
            });
        }

        public void StopMonitoring()
        {
            _systemInfoService.StopMonitoring();
            TelemetryReporterService.Instance.Dispose();
        }

        private System.Threading.Timer _messageDismissTimer;

        public void ShowMessage(string message)
        {
            InAppMessage = message;
            _messageDismissTimer?.Dispose();
            if (!string.IsNullOrEmpty(message))
            {
                _messageDismissTimer = new System.Threading.Timer(_ =>
                {
                    Application.Current?.Dispatcher?.Invoke(() =>
                    {
                        InAppMessage = null;
                    });
                }, null, 4000, System.Threading.Timeout.Infinite);
            }
        }

        private void ApplyTheme(bool darkMode)
        {
            var appResources = Application.Current?.Resources;
            if (appResources != null)
            {
                string themeUri = darkMode ? "Resources/Themes/DarkTheme.xaml" : "Resources/Themes/LightTheme.xaml";
                var newTheme = new ResourceDictionary { Source = new Uri(themeUri, UriKind.Relative) };

                ResourceDictionary oldTheme = null;
                foreach (var dict in appResources.MergedDictionaries)
                {
                    if (dict.Source != null &&
                        (dict.Source.OriginalString.Contains("DarkTheme.xaml") ||
                         dict.Source.OriginalString.Contains("LightTheme.xaml")))
                    {
                        oldTheme = dict;
                        break;
                    }
                }

                if (oldTheme != null)
                {
                    appResources.MergedDictionaries.Remove(oldTheme);
                }
                appResources.MergedDictionaries.Insert(0, newTheme);
            }

            if (!_isLoadingConfig && _configService.Current != null && _configService.Current.Appearance != null)
            {
                _configService.Current.Appearance.Theme = darkMode ? "dark" : "light";
                _configService.Save(_configService.Current);
            }

            // Re-apply accent and custom colors on top of newly merged theme dictionary
            ApplyAppearance(_configService.Current?.Appearance);
        }

        #endregion

        #region Phase 6 Settings Operations (Branding, Appearance, Tabs, Security, Backup, About)

        public void BrowseLogo()
        {
            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Shop Logo",
                Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.ico)|*.png;*.jpg;*.jpeg;*.bmp;*.ico|All Files (*.*)|*.*"
            };
            if (ofd.ShowDialog() == true)
            {
                try
                {
                    string ext = Path.GetExtension(ofd.FileName);
                    string destDir = _configService.AssetsDirectory;
                    Directory.CreateDirectory(destDir);

                    try
                    {
                        foreach (var old in Directory.GetFiles(destDir, "logo.*"))
                        {
                            File.Delete(old);
                        }
                    }
                    catch { }

                    string destFile = Path.Combine(destDir, $"logo{ext}");
                    File.Copy(ofd.FileName, destFile, true);

                    ShopLogoPath = PathHelper.CollapsePath(destFile);
                    LoadShopLogo(destFile);

                    if (_configService.Current?.Branding != null)
                    {
                        _configService.Current.Branding.Logo = ShopLogoPath;
                        SaveConfig();
                    }
                }
                catch (Exception ex)
                {
                    ShowMessage($"Failed to set logo: {ex.Message}");
                }
            }
        }

        public void ClearLogo()
        {
            ShopLogoPath = null;
            ShopLogoSource = null;
            try
            {
                string destDir = _configService.AssetsDirectory;
                if (Directory.Exists(destDir))
                {
                    foreach (var old in Directory.GetFiles(destDir, "logo.*"))
                    {
                        File.Delete(old);
                    }
                }
            }
            catch { }

            if (_configService.Current?.Branding != null)
            {
                _configService.Current.Branding.Logo = null;
                SaveConfig();
            }
        }

        public void BrowseWallpaper()
        {
            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Select Wallpaper Image",
                Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|All Files (*.*)|*.*"
            };
            if (ofd.ShowDialog() == true)
            {
                try
                {
                    string ext = Path.GetExtension(ofd.FileName);
                    string destDir = _configService.AssetsDirectory;
                    Directory.CreateDirectory(destDir);

                    try
                    {
                        foreach (var old in Directory.GetFiles(destDir, "wallpaper.*"))
                        {
                            File.Delete(old);
                        }
                    }
                    catch { }

                    string destFile = Path.Combine(destDir, $"wallpaper{ext}");
                    File.Copy(ofd.FileName, destFile, true);

                    WallpaperPath = PathHelper.CollapsePath(destFile);
                    LoadWallpaper(destFile);

                    if (_configService.Current?.Branding != null)
                    {
                        _configService.Current.Branding.Wallpaper = WallpaperPath;
                        SaveConfig();
                    }
                }
                catch (Exception ex)
                {
                    ShowMessage($"Failed to set wallpaper: {ex.Message}");
                }
            }
        }

        public void ClearWallpaper()
        {
            WallpaperPath = null;
            WallpaperSource = null;
            try
            {
                string destDir = _configService.AssetsDirectory;
                if (Directory.Exists(destDir))
                {
                    foreach (var old in Directory.GetFiles(destDir, "wallpaper.*"))
                    {
                        File.Delete(old);
                    }
                }
            }
            catch { }

            if (_configService.Current?.Branding != null)
            {
                _configService.Current.Branding.Wallpaper = null;
                SaveConfig();
            }
        }

        public void ApplyCustomColors()
        {
            var config = _configService.Current;
            if (config == null) return;

            if (config.Appearance.CustomColors == null)
            {
                config.Appearance.CustomColors = new CustomColorsConfig();
            }

            config.Appearance.CustomColors.Background = string.IsNullOrWhiteSpace(CustomBgColor) ? null : CustomBgColor.Trim();
            config.Appearance.CustomColors.Surface = string.IsNullOrWhiteSpace(CustomSurfaceColor) ? null : CustomSurfaceColor.Trim();
            config.Appearance.CustomColors.Text = string.IsNullOrWhiteSpace(CustomTextColor) ? null : CustomTextColor.Trim();
            config.Appearance.CustomColors.Accent = string.IsNullOrWhiteSpace(CustomAccentColor) ? null : CustomAccentColor.Trim();

            ApplyAppearance(config.Appearance);
            SaveConfig();
        }

        public void ResetAppearanceDefaults()
        {
            var config = _configService.Current;
            if (config == null) return;

            config.Appearance.CustomColors = null;
            config.Appearance.Accent = "#0284C7";
            SelectedAccentColor = "#0284C7";
            CustomBgColor = null;
            CustomSurfaceColor = null;
            CustomTextColor = null;
            CustomAccentColor = null;

            ApplyTheme(IsDarkMode);
            ApplyAppearance(config.Appearance);
            SaveConfig();
        }

        public void ApplyAppearance(AppearanceConfig appearance)
        {
            if (appearance == null) return;

            var res = Application.Current?.Resources;
            if (res == null) return;

            // 1. Accent color
            string accentHex = !string.IsNullOrEmpty(appearance.CustomColors?.Accent)
                ? appearance.CustomColors.Accent
                : (!string.IsNullOrEmpty(appearance.Accent) ? appearance.Accent : "#0284C7");

            try
            {
                if (ColorConverter.ConvertFromString(accentHex) is Color accentColor)
                {
                    var accentBrush = new SolidColorBrush(accentColor);
                    accentBrush.Freeze();
                    res["Brush.Accent"] = accentBrush;

                    byte r = (byte)Math.Max(0, accentColor.R - 25);
                    byte g = (byte)Math.Max(0, accentColor.G - 25);
                    byte b = (byte)Math.Max(0, accentColor.B - 25);
                    var hoverBrush = new SolidColorBrush(Color.FromArgb(accentColor.A, r, g, b));
                    hoverBrush.Freeze();
                    res["Brush.AccentHover"] = hoverBrush;
                }
            }
            catch { }

            // 2. Custom Background, Surface, Text
            if (appearance.CustomColors != null)
            {
                try
                {
                    if (!string.IsNullOrEmpty(appearance.CustomColors.Background) &&
                        ColorConverter.ConvertFromString(appearance.CustomColors.Background) is Color bgColor)
                    {
                        var bgBrush = new SolidColorBrush(bgColor);
                        bgBrush.Freeze();
                        res["Brush.Background"] = bgBrush;
                    }

                    if (!string.IsNullOrEmpty(appearance.CustomColors.Surface) &&
                        ColorConverter.ConvertFromString(appearance.CustomColors.Surface) is Color surfaceColor)
                    {
                        var surfaceBrush = new SolidColorBrush(surfaceColor);
                        surfaceBrush.Freeze();
                        res["Brush.Surface"] = surfaceBrush;

                        byte hr = (byte)Math.Min(255, surfaceColor.R + 15);
                        byte hg = (byte)Math.Min(255, surfaceColor.G + 15);
                        byte hb = (byte)Math.Min(255, surfaceColor.B + 15);
                        var hoverBrush = new SolidColorBrush(Color.FromArgb(surfaceColor.A, hr, hg, hb));
                        hoverBrush.Freeze();
                        res["Brush.SurfaceHover"] = hoverBrush;
                    }

                    if (!string.IsNullOrEmpty(appearance.CustomColors.Text) &&
                        ColorConverter.ConvertFromString(appearance.CustomColors.Text) is Color textColor)
                    {
                        var textBrush = new SolidColorBrush(textColor);
                        textBrush.Freeze();
                        res["Brush.TextPrimary"] = textBrush;
                    }
                }
                catch { }
            }

            // 3. Font Family
            string fontFamilyName = !string.IsNullOrEmpty(appearance.FontFamily) ? appearance.FontFamily : "Segoe UI";
            try
            {
                CurrentFontFamily = new FontFamily(fontFamilyName);
            }
            catch { }

            // 4. Font Scale
            double scale = appearance.FontScale > 0 ? appearance.FontScale : 1.0;
            _fontScale = scale;
            OnPropertyChanged(nameof(FontScale));
            OnPropertyChanged(nameof(FontScaleDisplay));
            OnPropertyChanged(nameof(RootFontSize));
        }

        public void MoveTabUp(TabModel tab)
        {
            if (tab == null) return;
            int idx = Tabs.IndexOf(tab);
            if (idx > 0)
            {
                Tabs.Move(idx, idx - 1);
                SelectedSettingsTab = tab;
                SaveConfig();
            }
        }

        public void MoveTabDown(TabModel tab)
        {
            if (tab == null) return;
            int idx = Tabs.IndexOf(tab);
            if (idx >= 0 && idx < Tabs.Count - 1)
            {
                Tabs.Move(idx, idx + 1);
                SelectedSettingsTab = tab;
                SaveConfig();
            }
        }

        public void AddTab()
        {
            string name = (AddTabName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name)) return;

            var newTab = new TabModel
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Icon = string.IsNullOrEmpty(AddTabIcon) ? "folder" : AddTabIcon
            };

            Tabs.Add(newTab);
            SelectedSettingsTab = newTab;
            AddTabName = string.Empty;
            AddTabIcon = "folder";
            ProgramItemViewModel.AllTabs = Tabs;
            SaveConfig();
        }

        public void PromptDeleteTab(TabModel tab)
        {
            if (tab == null) return;

            if (Tabs.Count <= 1)
            {
                ShowMessage("Cannot delete the last remaining tab. At least one tab is required.");
                return;
            }

            int count = AllItems.Count(i => i.TabId == tab.Id);
            if (count == 0)
            {
                Tabs.Remove(tab);
                if (SelectedTab == tab)
                {
                    SelectedTab = Tabs.FirstOrDefault();
                }
                SelectedSettingsTab = Tabs.FirstOrDefault();
                ProgramItemViewModel.AllTabs = Tabs;
                SaveConfig();
                return;
            }

            _pendingDeleteTab = tab;
            PendingDeleteTabItemCount = count;
            PendingDeleteTabName = tab.Name;

            AvailableMoveTargetTabs.Clear();
            foreach (var t in Tabs)
            {
                if (t.Id != tab.Id)
                {
                    AvailableMoveTargetTabs.Add(t);
                }
            }
            SelectedMoveTargetTab = AvailableMoveTargetTabs.FirstOrDefault();

            ModalTitle = "Delete Tab";
            CurrentDialog = DialogType.TabDeletePrompt;
        }

        public void SubmitDeleteTabMove()
        {
            if (_pendingDeleteTab == null || SelectedMoveTargetTab == null) return;

            var itemsToMove = AllItems.Where(i => i.TabId == _pendingDeleteTab.Id).ToList();
            MoveItemsToTab(itemsToMove, SelectedMoveTargetTab.Id);

            Tabs.Remove(_pendingDeleteTab);
            if (SelectedTab == _pendingDeleteTab)
            {
                SelectedTab = SelectedMoveTargetTab;
            }
            SelectedSettingsTab = SelectedMoveTargetTab;
            ProgramItemViewModel.AllTabs = Tabs;

            _pendingDeleteTab = null;
            UpdateFilteredItems();
            SaveConfig();
            OpenSettings(2);
        }

        public void SubmitDeleteTabAll()
        {
            if (_pendingDeleteTab == null) return;

            var itemsToDelete = AllItems.Where(i => i.TabId == _pendingDeleteTab.Id).ToList();
            foreach (var item in itemsToDelete)
            {
                AllItems.Remove(item);
                try
                {
                    string iconPath = Path.Combine(_configService.AssetsDirectory, "icons", $"{item.Id}.png");
                    if (File.Exists(iconPath))
                    {
                        File.Delete(iconPath);
                    }
                }
                catch { }
            }

            Tabs.Remove(_pendingDeleteTab);
            if (SelectedTab == _pendingDeleteTab)
            {
                SelectedTab = Tabs.FirstOrDefault();
            }
            SelectedSettingsTab = Tabs.FirstOrDefault();
            ProgramItemViewModel.AllTabs = Tabs;

            _pendingDeleteTab = null;
            UpdateFilteredItems();
            SaveConfig();
            OpenSettings(2);
        }

        public void OpenTabIconPicker(object target)
        {
            _iconPickerTarget = target;
            ModalTitle = "Choose Tab Icon";
            CurrentDialog = DialogType.IconPicker;
        }

        public void SelectTabIcon(string iconName)
        {
            if (string.IsNullOrEmpty(iconName)) return;

            if (_iconPickerTarget is TabModel tab)
            {
                tab.Icon = iconName;
                SaveConfig();
            }
            else if (_iconPickerTarget is string s && s == "addTab")
            {
                AddTabIcon = iconName;
            }

            _iconPickerTarget = null;
            OpenSettings(2);
        }

        public void ProcessSecurityPasswordChange(string newPassword, string confirmPassword)
        {
            SecurityError = null;
            SecuritySuccess = null;

            if (!_passwordService.ValidateNewPassword(newPassword, confirmPassword, out string validationError))
            {
                SecurityError = validationError;
                return;
            }

            var config = _configService.Current;
            string newHash = _passwordService.ComputeHash(newPassword);
            if (config != null)
            {
                string previousHash = config.PasswordHash;
                bool previousMustChange = config.MustChangePassword;

                config.PasswordHash = newHash;
                config.MustChangePassword = false;
                if (!_configService.Save(config))
                {
                    config.PasswordHash = previousHash;
                    config.MustChangePassword = previousMustChange;
                    OnPropertyChanged(nameof(MustChangePassword));
                    SecurityError = "Failed to save password change to disk. Please verify file permissions.";
                    return;
                }
                OnPropertyChanged(nameof(MustChangePassword));
                LoggerService.Instance.Info("Administrator password updated via Settings.");
            }

            SecuritySuccess = "Password successfully updated.";
        }

        public void ExportBackup()
        {
            BackupStatusMessage = null;
            BackupErrorMessage = null;

            SaveConfig();

            var sfd = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Configuration Backup",
                FileName = $"ChromaticMenu_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.zip",
                Filter = "ZIP Archive (*.zip)|*.zip"
            };

            if (sfd.ShowDialog() == true)
            {
                if (_exportImportService.ExportBackup(sfd.FileName, out string error))
                {
                    BackupStatusMessage = $"Configuration exported successfully to:\n{sfd.FileName}";
                }
                else
                {
                    BackupErrorMessage = error;
                }
            }
        }

        public void ImportBackup()
        {
            BackupStatusMessage = null;
            BackupErrorMessage = null;

            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import Configuration Backup",
                Filter = "ZIP Archive (*.zip)|*.zip"
            };

            if (ofd.ShowDialog() == true)
            {
                if (_exportImportService.ImportBackup(ofd.FileName, out int brokenCount, out string error))
                {
                    LoadConfig();
                    LoadItems();
                    BackupStatusMessage = $"Backup imported successfully!\n{brokenCount} program(s) have broken paths on this computer.";
                }
                else
                {
                    BackupErrorMessage = error;
                }
            }
        }

        public void OpenConfigFolder()
        {
            try
            {
                string dir = _configService.DataDirectory;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
            }
            catch (Exception ex)
            {
                ShowMessage($"Failed to open folder: {ex.Message}");
            }
        }

        public void OpenLogFolder()
        {
            try
            {
                string dir = Path.Combine(_configService.DataDirectory, "logs");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{dir}\"");
            }
            catch (Exception ex)
            {
                ShowMessage($"Failed to open folder: {ex.Message}");
            }
        }

        public async Task CheckForUpdatesAsync()
        {
            if (IsCheckingForUpdates || IsDownloadingUpdate) return;

            IsCheckingForUpdates = true;
            UpdateStatusMessage = "Checking for latest release...";
            OnPropertyChanged(nameof(DeepFreezeStatusText));
            OnPropertyChanged(nameof(IsDeepFreezeFrozen));
            OnPropertyChanged(nameof(IsDeepFreezeThawed));
            OnPropertyChanged(nameof(CanSafelyUpdate));

            try
            {
                var result = await _updateService.CheckForUpdatesAsync(AppVersion);
                IsUpdateAvailable = result.HasUpdate;
                LatestVersionTag = result.LatestVersion;
                _latestDownloadUrl = result.DownloadUrl;
                IsUpdateBlockedByDeepFreeze = result.IsBlockedByDeepFreeze;
                UpdateStatusMessage = result.StatusMessage;
            }
            catch (Exception ex)
            {
                UpdateStatusMessage = $"Update check failed: {ex.Message}";
            }
            finally
            {
                IsCheckingForUpdates = false;
            }
        }

        public async Task ApplyUpdateAsync()
        {
            if (IsDownloadingUpdate || !_isUpdateAvailable) return;

            // Strict safeguard: Check Deep Freeze state
            if (_deepFreezeService.GetDeepFreezeState() == DeepFreezeState.Frozen)
            {
                IsUpdateBlockedByDeepFreeze = true;
                UpdateStatusMessage = "Deep Freeze is Boot Frozen! Reboot into Thawed mode before updating.";
                ShowMessage("Cannot apply update while Deep Freeze is Boot Frozen. Please boot into Thawed mode first.");
                return;
            }

            if (string.IsNullOrWhiteSpace(_latestDownloadUrl))
            {
                UpdateStatusMessage = "No installer package available for this release.";
                return;
            }

            IsDownloadingUpdate = true;
            UpdateProgressPercent = 0;
            UpdateStatusMessage = "Downloading update package...";

            bool success = await _updateService.DownloadAndApplyUpdateAsync(
                _latestDownloadUrl,
                progress =>
                {
                    UpdateProgressPercent = progress;
                    UpdateStatusMessage = $"Downloading update... {progress}%";
                },
                error =>
                {
                    UpdateStatusMessage = $"Update error: {error}";
                    ShowMessage(error);
                });

            if (!success)
            {
                IsDownloadingUpdate = false;
            }
        }

        #endregion

        #region Telemetry Settings & Request a Game

        private void LoadTelemetryInputs(TelemetrySettings telemetry)
        {
            telemetry = telemetry ?? new TelemetrySettings();
            TelemetryEnabled = telemetry.Enabled;
            TelemetryUrlInput = telemetry.SupabaseUrl ?? string.Empty;
            TelemetryKeyInput = telemetry.SupabaseAnonKey ?? string.Empty;
            TelemetryIntervalInput = TelemetryDefaults.ClampInterval(telemetry.HeartbeatIntervalSeconds).ToString();
            OnPropertyChanged(nameof(IsTelemetryConfigured));
        }

        private void RefreshTelemetryPage()
        {
            TelemetrySettingsMessage = null;
            TelemetrySettingsError = null;
            TelemetryTestResult = null;
            TelemetryServiceStatus = "Checking...";
            OnlineService.Instance.GetServiceStatusAsync().ContinueWith(
                t => TelemetryServiceStatus = t.Result,
                TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void ApplyTelemetrySettings()
        {
            TelemetrySettingsMessage = null;
            TelemetrySettingsError = null;

            string url = (TelemetryUrlInput ?? string.Empty).Trim().TrimEnd('/');
            if (url.Length > 0 &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                TelemetrySettingsError = "The Supabase URL must start with https://";
                return;
            }

            string key = (TelemetryKeyInput ?? string.Empty).Trim();
            if ((url.Length == 0) != (key.Length == 0))
            {
                TelemetrySettingsError = "Enter both the Supabase URL and the publishable/anon key, or leave both empty.";
                return;
            }
            if (TelemetryDefaults.IsSecretKey(key))
            {
                TelemetrySettingsError = "Never use an sb_secret_ (secret) key here—it bypasses all security. Use only the sb_publishable_ (or legacy anon) key.";
                return;
            }

            if (!int.TryParse((TelemetryIntervalInput ?? string.Empty).Trim(), out int interval) ||
                interval < TelemetryDefaults.MinIntervalSeconds || interval > TelemetryDefaults.MaxIntervalSeconds)
            {
                TelemetrySettingsError = $"The heartbeat interval must be a whole number from {TelemetryDefaults.MinIntervalSeconds} to {TelemetryDefaults.MaxIntervalSeconds} seconds.";
                return;
            }

            var telemetry = _configService.Current?.Telemetry;
            if (telemetry == null) return;

            telemetry.SupabaseUrl = url.Length == 0 ? null : url;
            telemetry.SupabaseAnonKey = key.Length == 0 ? null : key;
            telemetry.HeartbeatIntervalSeconds = interval;
            TelemetryUrlInput = url;
            TelemetryKeyInput = key;
            TelemetryIntervalInput = interval.ToString();

            SaveConfig();
            OnPropertyChanged(nameof(IsTelemetryConfigured));
            LoadTools();
            TelemetrySettingsMessage = url.Length == 0
                ? "Saved. No Supabase project is set, so nothing is sent from this PC."
                : "Saved. The telemetry service applies it within a few seconds.";
        }

        private void ClearTelemetryProject()
        {
            TelemetryUrlInput = string.Empty;
            TelemetryKeyInput = string.Empty;
            ApplyTelemetrySettings();
        }

        private async Task TestTelemetryConnectionAsync()
        {
            if (IsTestingTelemetry) return;
            IsTestingTelemetry = true;
            TelemetryTestOk = false;
            TelemetryTestResult = "Testing connection...";
            try
            {
                string error = await OnlineService.Instance.TestConnectionAsync(TelemetryUrlInput, TelemetryKeyInput);
                TelemetryTestOk = error == null;
                TelemetryTestResult = error ?? "Connected. Supabase accepted the URL and key.";
            }
            finally
            {
                IsTestingTelemetry = false;
            }
        }

        private void OpenRequestGameDialog()
        {
            if (MustChangePassword)
            {
                ForceMandatoryPasswordChange();
                return;
            }

            var remaining = OnlineService.Instance.GameRequestCooldownRemaining;
            if (remaining > TimeSpan.Zero)
            {
                int minutes = (int)Math.Ceiling(remaining.TotalMinutes);
                ShowMessage($"You can send another request in {minutes} minute{(minutes == 1 ? "" : "s")}.");
                return;
            }

            GameRequestTitle = string.Empty;
            GameRequestDescription = string.Empty;
            GameRequestError = null;
            ModalTitle = "Request a Game";
            CurrentDialog = DialogType.RequestGame;
        }

        private async Task SubmitGameRequestAsync()
        {
            if (IsSendingGameRequest || CurrentDialog != DialogType.RequestGame) return;

            string title = (GameRequestTitle ?? string.Empty).Trim();
            if (title.Length == 0)
            {
                GameRequestError = "Please enter the game title.";
                return;
            }

            IsSendingGameRequest = true;
            GameRequestError = null;
            try
            {
                string error = await OnlineService.Instance.SendGameRequestAsync(
                    _configService.Current?.Telemetry, ShopName, title, GameRequestDescription);

                if (error == null)
                {
                    CloseModal();
                    ShowMessage("Request sent. Thank you!");
                }
                else
                {
                    GameRequestError = error;
                }
            }
            finally
            {
                IsSendingGameRequest = false;
            }
        }

        #endregion
    }
}
