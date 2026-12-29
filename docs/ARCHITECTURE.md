# 系統架構與技術文件

本文件說明 **mini檔案總管（MiniExplorer）** 的整體架構、分層、相依注入、執行緒模型
與主要資料流。若想了解各模組的設計取捨與資料結構，請參閱 [系統設計文件](DESIGN.md)。

## 1. 技術基線

| 項目 | 內容 |
| --- | --- |
| 語言 | C# 13（Nullable、ImplicitUsings、file-scoped namespace） |
| 目標框架 | `net10.0-windows10.0.22000.0` |
| 最低平台 | Windows 11 Build 22000（x64／ARM64） |
| UI 框架 | WinUI 3（Microsoft.WindowsAppSDK 1.8） |
| 部署模式 | 非封裝（`WindowsPackageType=None`） |
| MVVM | CommunityToolkit.Mvvm 8.4 |
| 應用程式宿主 | Microsoft.Extensions.Hosting（DI + Logging） |
| 單元測試 | xUnit 2.9 |
| 套件管理 | Central Package Management（`Directory.Packages.props`） |
| 編譯政策 | `TreatWarningsAsErrors=true`，0 警告 0 錯誤 |

## 2. 分層架構

```
┌──────────────────────────────────────────────────────────────┐
│ Views（XAML）                                                 │
│  MainWindow / ExplorerPaneControl / PreviewPaneControl        │
│  ResizeGrip                                                   │
└───────────────▲───────────────────────────────┬──────────────┘
                │ x:Bind / 事件                   │ 使用者輸入
┌───────────────┴───────────────────────────────▼──────────────┐
│ ViewModels（CommunityToolkit.Mvvm）                            │
│  MainViewModel                                                │
│   ├─ ExplorerPaneViewModel（左／右）                           │
│   │    └─ ExplorerTabViewModel（每個頁籤）                     │
│   ├─ FolderTreeViewModel / BookmarksBarViewModel              │
│   ├─ PreviewPaneViewModel / SettingsViewModel                 │
│   └─ ColumnLayoutViewModel                                    │
└───────────────▲───────────────────────────────┬──────────────┘
                │ 介面呼叫                        │ 事件回呼
┌───────────────┴───────────────────────────────▼──────────────┐
│ Services（商業邏輯與系統整合）                                 │
│  FileSystemService / ShellFileOperationService                │
│  ShellIconService / FilePreviewService                        │
│  JsonSettingsService / ThemeService / WindowStateService      │
│  LocalizationService                                          │
└───────────────▲───────────────────────────────┬──────────────┘
                │ .NET / Win32 / WinRT           │
┌───────────────┴───────────────────────────────▼──────────────┐
│ Models（資料結構）與 Helpers（轉換器、格式化、工具）            │
└──────────────────────────────────────────────────────────────┘
```

- **Views** 僅負責版面、視覺狀態與輸入事件；不直接 new 服務。
- **ViewModels** 協調服務與狀態，透過 `ObservableObject` 通知 UI。
- **Services** 封裝檔案系統、Shell 互通、設定與主題等可測試邏輯。
- **Models/Helpers** 為純資料與工具，無 UI 相依（除 `FileSystemItem.Icon` 使用
  `ImageSource` 外）。

## 3. 啟動流程與相依注入

`App.xaml.cs` 使用 `Host.CreateDefaultBuilder()` 建立 DI 容器，並註冊所有服務與
ViewModel：

```
App()
 ├─ InitializeComponent()
 ├─ Host.CreateDefaultBuilder()
 │   ├─ Logging：清除預設 provider，Debug 版加 AddDebug
 │   └─ ConfigureServices：註冊 Singleton 服務、ViewModel、MainWindow
 └─ UnhandledException 掛鉤

OnLaunched()
 ├─ _host.Start()
 ├─ Resources["SharedColumnLayout"] = ColumnLayoutViewModel
 ├─ _window = GetRequiredService<MainWindow>()
 ├─ _window.Closed += ...（釋放 Host）
 └─ _window.Activate()
```

`MainWindow` 建構時會：

1. `InitializeComponent()`、設定自訂標題列與圖示。
2. `ThemeService.Initialize(this)` 訂閱系統色彩變更。
3. **在 `Activate()` 之前** 呼叫 `ViewModel.PreloadSettings()` 與
   `WindowStateService.AttachAndRestore(...)`，避免啟動時視窗先出現在預設位置再跳動。
4. `ConfigureDispatcher(...)` 提供 ViewModel 將工作排回 UI 執行緒的委派。
5. 連接三個窗格控制項事件。
6. `RootGrid.Loaded` 後才 `InitializeAsync(...)` 還原頁籤與資料。

## 4. 主要元件職責

### 4.1 ViewModels

| ViewModel | 職責 |
| --- | --- |
| `MainViewModel` | 全域狀態（1～3 窗格、預覽、隱藏檔、檢視模式、狀態列、提示橫幅）、三個窗格與子 ViewModel 的協調、設定載入／儲存、跨窗格操作 |
| `ExplorerPaneViewModel` | 單一窗格顯示的頁籤：新增／關閉／復原／複製、與其他窗格互換、工作階段匯出與還原 |
| `TabCollectionViewModel` | 所有窗格共用的頁籤清單與最近關閉紀錄 |
| `ExplorerTabViewModel` | 單一頁籤：導覽歷史、目錄載入、篩選、三段排序與每目錄排序記憶、即時監控、延遲載入圖示、錯誤／空狀態 |
| `FolderTreeViewModel` | 左側快速存取與磁碟機樹，展開節點時延遲載入子資料夾 |
| `BookmarksBarViewModel` | 書籤集合的新增／移除／改名，與 JSON 匯入／匯出 |
| `PreviewPaneViewModel` | 依選取項目載入預覽資料，管理取消與可見性 |
| `SettingsViewModel` | 顯示模式、主題、隱藏檔、預設檢視模式，版本資訊 |
| `ColumnLayoutViewModel` | 四個欄位寬度的共用狀態，繫結至 `Application.Resources` |

### 4.2 Services

| 服務 | 職責 |
| --- | --- |
| `FileSystemService` | 目錄列舉（隱藏檔過濾）、快速存取／磁碟節點、非同步磁碟空間、節流 `FileSystemWatcher` |
| `ShellFileOperationService` | 剪貼簿（StorageItems 互通）、複製／移動／刪除（經 `ShellFileOperation` 於 STA 執行緒呼叫 `IFileOperation`）、改名、新增、建立複本、ZIP 壓縮／解壓縮（含 Zip-Slip 檢查）、以系統管理員身分執行、開啟、開啟方式、在 Explorer 顯示、終端機、複製文字、屬性視窗（`ShellExecuteExW`） |
| `ShellContextMenuService` | 透過 `IShellFolder` + `IContextMenu`/`IContextMenu2`/`IContextMenu3` + `SetWindowSubclass` 呼叫 Windows 原生 Shell 右鍵選單（含第三方擴充），支援項目與背景選單 |
| `DirectorySortService` | 以目錄路徑為鍵（不分大小寫、正規化）記憶排序欄位與方向，載入／匯出至設定，變更時發出事件 |
| `FileLoggerProvider` | 將 Warning 以上記錄由背景執行緒寫入 `logs/app.log`（1 MB 輪替） |
| `ShellIconService` | 以 Shell 縮圖 API 取得圖示，`ConcurrentDictionary` 快取（上限 512 筆） |
| `FilePreviewService` | 圖片／文字／不支援類型判斷，文字最多 64 KB 並偵測 BOM |
| `JsonSettingsService` | `settings.json` 讀寫（原子寫入、`SemaphoreSlim` 防並發）、損毀備份、書籤匯入／匯出 |
| `ThemeService` | 切換主題資源字典、`ElementTheme`、標題列色彩、跟隨系統色彩變更 |
| `WindowStateService` | 還原／擷取視窗位置、大小、最大化，含多螢幕工作區防呆 |
| `LocalizationService` | 以 `ResourceLoader` 取得 `zh-Hant` 資源字串，失敗時回退 |

## 5. 執行緒模型與非同步設計

- **UI 執行緒**：所有 `ObservableCollection` 異動、XAML 繫結更新、對話框顯示。
- **背景執行緒**：目錄列舉、篩選／排序、圖示與縮圖擷取、檔案複製／移動／刪除、
  磁碟空間查詢，皆透過 `Task.Run` 或 async API。
- **UI 派送**：`MainViewModel.ConfigureDispatcher` 注入
  `DispatcherQueue.TryEnqueue`，讓背景工作完成後安全回到 UI 執行緒。
- **取消機制**：每個頁籤以 `_loadCts` 取消前次載入，並以 `VisibleIconLoader` 清空前次圖示佇列。
- **批次更新**：`RangeObservableCollection.ReplaceAll` 以單次 `Reset` 通知取代逐筆 `Add`，
  避免大量項目造成 UI 卡頓。
- **原地同步**：`SyncItemsInPlace` 在同目錄靜默重新整理時原地更新既有項目屬性，
  不替換集合元素，避免 `ListViewItem` 重建與閃爍。

## 6. 主要資料流

### 6.1 進入資料夾

```
使用者雙擊資料夾 / 網址列輸入
        │
        ▼
ExplorerTabViewModel.NavigateAsync(path)
        │
        ▼
LoadDirectoryInternalAsync(path)
        ├─ 取消前次載入
        ├─ FileSystemService.GetItemsAsync (Task.Run)
        ├─ Task.Run：篩選、排序、預填已快取圖示
        ├─ 更新 CurrentPath / Breadcrumbs / 導覽歷史與旗標（僅載入成功時）
        ├─ Items.ReplaceAll(...) 或 SyncItemsInPlace(...)
        └─ AttachWatcher(path)（同目錄不重建）
        │
        ▼
UI 更新清單、狀態列、預覽窗格
```

### 6.2 檔案系統即時同步

```
FileSystemWatcher (Created/Deleted/Renamed/Changed)
        │  400ms 防抖
        ▼
DebouncedDirectoryWatcher 回呼
        │  經 DispatcherQueue 回到 UI 執行緒
        ▼
ExplorerTabViewModel.LoadDirectoryInternalAsync(current, isSilentRefresh: true)
        └─ SyncItemsInPlace：只更新有變動的項目，保留捲動位置與圖示
```

### 6.3 圖示延遲載入

1. 載入目錄後，先以 `TryGetCachedIcon` 預填已快取圖示，讓清單立即可見。
2. 清單的 `ContainerContentChanging` 通知 `VisibleIconLoader`，只為可見項目載入圖示
   （同時最多 4 筆），捲離畫面者移出佇列。
3. `ShellIconService` 依「資料夾／唯一圖示副檔名／一般副檔名」建立快取鍵，
   避免重複呼叫 Shell。

### 6.4 設定載入與儲存

```
啟動：PreloadSettings() → JsonSettingsService.Load()（同步，於 Activate 前）
關閉：AppWindow.Closing → SaveSettingsSync()（同步原子寫入，避免死鎖）
日常：屬性變更 → SaveSettingsAsync()（非同步，SemaphoreSlim 序列化）
```

## 7. 設定與資料模型

主要設定物件 `AppSettings`（JSON camelCase、列舉以字串表示）：

- `DisplayMode`、`ThemePreset`
- `WindowState`（X、Y、Width、Height、IsMaximized）
- `SidebarWidth`、`PreviewPaneWidth`、`LeftPaneWeight`／`RightPaneWeight`／`ThirdPaneWeight`、`ColumnWidths`（含 `ColumnOrder`、`HiddenColumns`）
- `PaneCount`（1～3）、`IsDualPaneEnabled`（舊版相容）、`IsPreviewPaneVisible`、`ShowHiddenFiles`、`DefaultViewMode`
- `LeftPaneTabs`／`RightPaneTabs`／`ThirdPaneTabs`（`TabSessionState`）與作用中索引
- `Bookmarks`（`BookmarkItem`）
- `DirectorySortPreferences`（`Dictionary<string, DirectorySortPreference>`）：
  各目錄的排序欄位與方向

寫入採「先寫 `.tmp` 再 `File.Move(overwrite)`」的原子策略；讀取失敗時備份為
`settings.json.corrupt.<yyyyMMddHHmmss>.bak` 後回退預設值。

## 8. 主題與視覺資源

- 共 10 款主題，每款為一個 `ResourceDictionary`（`Styles/Themes/*.xaml`），內含
  `Light` 與 `Dark` 兩組 `ThemeDictionaries`，定義背景、表面、卡片、邊框、強調色、
  文字、滑鼠移入等筆刷。
- `ThemeService.ApplyTheme` 動態替換合併字典，並以「先切相反主題再切目標主題」
  強制 WinUI 重新評估 `ThemeResource`。
- 共用尺寸與樣式集中於 `Styles/CommonStyles.xaml`（4 DIP 格線、24 DIP 列高、圓角）。

## 9. 錯誤處理與記錄

- 所有服務以 `ILogger<T>` 記錄警告／錯誤，正式版清除主控台 provider，避免輸出到主控台；
  Warning 以上寫入 `%AppData%\MiniExplorer\logs\app.log`。
- `App.UnhandledException` 記錄未處理例外。
- UI 操作失敗以 `MainViewModel.ShowBanner(...)` 顯示提示，3 秒後自動消失。
- 目錄載入失敗時頁籤顯示 `InfoBar` 錯誤狀態並保留原資料夾清單；空資料夾顯示空狀態文字。

## 10. 測試架構

`tests/MiniExplorer.Tests` 以 xUnit 驗證不依賴 UI 的核心邏輯：

- `FileSystemServiceTests`：隱藏檔過濾、位元組格式化、麵包屑與檔名驗證。
- `JsonSettingsServiceTests`：設定往返（含每目錄排序與欄位順序）、損毀回退、書籤合併／取代匯入。
- `ColumnLayoutViewModelTests`：欄位順序重排、正規化、顯示／隱藏欄位與 `Name` 欄位鎖定。
- `ExplorerTabViewModelTests`：導覽歷史、篩選排序、每目錄排序還原、原地更新、批次更新通知。
- `ExplorerPaneViewModelTests`：頁籤鎖定／關閉／復原、工作階段還原、重複釋放安全。
- `DirectorySortServiceTests`：排序偏好的設定、正規化、載入與匯出。
- `ShellFileOperationServiceTests`：複製、移動、永久刪除、長路徑、建立複本命名、ZIP 壓縮／解壓縮。
- `VisibleIconLoaderTests`、`FileLoggerProviderTests`、`SingleInstanceGuardTests`、`DropOperationResolverTests`：
  圖示佇列、記錄輪替、單一實例與拖放規則。

執行方式：

```powershell
dotnet test tests/MiniExplorer.Tests/MiniExplorer.Tests.csproj -c Debug -p:Platform=x64
```
