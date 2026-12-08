# 開發紀錄

最新紀錄放最上面。每次開發工作都要更新，不要事後補寫。

---

## 2026-12-08 - v1.2.0

### 目標
實作「記住每一個目錄的排序方式」、擴充目錄與檔案右鍵選單至完整功能（含 Windows 原生 Shell 選單整合），並再新增五款主題色彩（共十款，每款均支援淺／深色模式）。

### 變更
- 每目錄排序記憶：新增 `Models/DirectorySortPreference.cs`、`Services/IDirectorySortService.cs`、`Services/DirectorySortService.cs`；更新 `Models/AppSettings.cs`、`ViewModels/ExplorerTabViewModel.cs`、`ViewModels/ExplorerPaneViewModel.cs`、`ViewModels/MainViewModel.cs` 與 `App.xaml.cs`，於切換目錄、重新啟動與還原頁籤工作階段時自動載入／保存各目錄的排序欄位與方向至 `%AppData%\MiniExplorer\settings.json`。
- 完整右鍵選單與 Windows 系統選單整合：
  - 新增 `Services/IShellContextMenuService.cs`、`Services/ShellContextMenuService.cs`，透過 `IShellFolder` + `IContextMenu` / `IContextMenu2` / `IContextMenu3` + `SetWindowSubclass` 支援呼叫系統完整右鍵選單（含第三方 Shell 擴充功能）。
  - 擴充 `Services/IFileOperationService.cs` 與 `Services/ShellFileOperationService.cs`：新增 `RunAsAdministrator`、`DuplicateItemsAsync`、`CompressToZipAsync`、`ExtractZipAsync`（含 Zip-Slip 路徑安全檢查）。
  - 擴充 `Views/Controls/ExplorerPaneControl.xaml.cs`、`Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs`：項目選單補齊「以系統管理員身分執行」、「建立複本」、「複製到...／移動到...」、「複製路徑與名稱」子選單、「壓縮成 ZIP 檔案」、「解壓縮至此／解壓縮至資料夾...」、動態剪貼簿狀態判斷與「顯示更多系統選項 (Windows 選單)」；空白區補齊「檢視方式」子選單、「排序方式」子選單、「反選」、「新增（資料夾／.txt／.md／自訂）」子選單、「將目前資料夾加入書籤列」與背景 Windows 系統選單；左側快速存取／本機磁碟樹狀目錄亦新增完整右鍵選單。
- 新增五款主題色彩：於 `Models/AppThemePreset.cs`、`Services/ThemeService.cs`、`Strings/zh-Hant/Resources.resw`、`Views/MainWindow.xaml.cs` 與 `Styles/Themes/` 新增 `SakuraPinkTheme.xaml`（櫻花粉）、`OceanTealTheme.xaml`（海洋青）、`SunsetOrangeTheme.xaml`（日落橘）、`CrimsonRedTheme.xaml`（緋紅焰）、`MidnightIndigoTheme.xaml`（午夜靛），共十款主題皆支援淺／深色獨立切換。
- 測試與文件：新增 `DirectorySortServiceTests`、`ShellFileOperationServiceTests`，擴充 `ExplorerTabViewModelTests` 與 `JsonSettingsServiceTests`（共 25 項單元測試全數通過）；更新 `Directory.Build.props`（`1.2.0`）、`CHANGELOG.md`、`RELEASE_NOTES.md`。
- 文件同步：更新 `README.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md`、`docs/BUILD.md` 與 `AGENTS.md` 專案專屬補充，反映 10 款主題、每目錄排序記憶、完整右鍵選單與 Shell 原生選單整合、ZIP 壓縮／解壓縮等功能。

### 問題與解法
- `ShellFileOperationServiceTests.DuplicateItemsAsync` 預期複本後綴為 `(2)`，但既有 `PathHelper.EnsureUniquePath` 起始索引為 `1`（`(1)`）→ 修正測試斷言對齊既有一致命名規則，全部 25 項測試通過。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-08 - v1.1.3（文件整備與首次 GitHub 發行）

### 目標
建立完整的繁體中文專案文件（專案說明、使用指南、系統架構與技術文件、系統設計文件、建置發行指南）、採用 MIT License，並將專案提交至 GitHub 私人儲存庫、發行 x64 非 Self-Contained 可攜 zip。

### 變更
- 根目錄：改寫 `README.md`（功能、系統需求、下載、建置、專案結構、文件索引、授權與隱私）；新增 `LICENSE`（MIT）、`CONTRIBUTING.md`、`SECURITY.md`、`.gitattributes`。
- `docs/`：新增 `USER_GUIDE.md`、`ARCHITECTURE.md`、`DESIGN.md`、`BUILD.md`；更新本開發紀錄。
- 發行：以 `dotnet publish -c Release -r win-x64 --self-contained false -p:Platform=x64 -p:WindowsPackageType=None` 產出 x64 非 Self-Contained 可攜版本並壓縮為 zip，上傳至 GitHub Release（不提供安裝檔）。
- 儲存庫：初始化 Git、以 `mark216tw <mark216tw@gmail.com>` 建立首個提交，推送至 GitHub 私人儲存庫。

### 問題與解法
- WinUI 3 非封裝應用程式仍需 Windows App SDK 執行階段，因此保留 `WindowsAppSDKSelfContained=true` 封裝 Windows App SDK，但以 `--self-contained false` 讓 .NET 執行階段由使用者另行安裝，達成「非 Self-Contained」的精簡 zip。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 官方 Release 僅提供非 Self-Contained 可攜 zip，不提供 MSIX／安裝程式。
- 尚未於實機桌面互動執行完整 GUI 手動驗收清單（已通過編譯與單元測試）。

---

## 2026-12-08 - v1.1.3

### 目標
於「更多」選單新增「關於」對話框、滑鼠停留頁籤顯示完整目錄路徑、大幅優化進入子目錄與大量檔案目錄的流暢度、徹底消除 `D:\TEMP` 等頻繁寫入目錄的閃爍現象，並補齊目錄與檔案右鍵選單的重要功能。

### 變更
- 更多選單「關於」：`MainWindow.xaml`、`MainWindow.xaml.cs`、`Strings/zh-Hant/Resources.resw` 於「更多選項（`...`）」選單新增分隔線與「關於 mini檔案總管」，點擊顯示圖示、組件 `Version`／`FileVersion`、平台支援、MIT 授權與本機隱私說明。
- 頁籤完整路徑提示：`ExplorerPaneControl.xaml` 為 `TabViewItem` 與標頭加入 `ToolTipService.ToolTip="{x:Bind CurrentPath, Mode=OneWay}"`，滑鼠停留即可顯示該頁籤的完整目錄路徑。
- 修復 `D:\TEMP` 清單閃爍：`FileSystemItem.cs` 將 `IsHidden`、`SizeBytes`、`SizeDisplay`、`DateModified`、`DateModifiedDisplay` 改為可觀察屬性並新增 `UpdateMetadataFrom`；`ExplorerPaneControl.xaml` 對應改為 `Mode=OneWay` 繫結；`ExplorerTabViewModel.cs` 的 `SyncItemsInPlace` 改為原地更新屬性而不以 `Items[i] = desired` 替換集合元素；`FileSystemService.cs` 將 `DebouncedDirectoryWatcher` 節流調整為 400ms。
- 優化進入子目錄與大量檔案目錄效能：新增 `Helpers/RangeObservableCollection.cs`（單次 `Reset` 取代逐筆 `Add` 通知）；`ExplorerTabViewModel.cs` 將篩選、排序與已快取圖示預填移至背景執行緒，並以 `Items.ReplaceAll` 單次更新清單、延遲載入圖示前先 `Task.Yield()` 且批次讓出 UI 執行緒；`ShellIconService.cs` 新增 `TryGetCachedIcon` 並將檔案檢查與 Shell 縮圖擷取移至背景執行緒；`MainViewModel.cs` 改為非同步更新磁碟剩餘空間。
- 擴充目錄與檔案右鍵選單與快捷鍵：`IFileOperationService.cs`、`ShellFileOperationService.cs` 新增 `OpenWith`、`CopyTextToClipboard`、`ShowProperties`（`ShellExecuteExW` 呼叫系統原生內容視窗）；`ExplorerPaneControl.xaml.cs`、`MainWindow.xaml.cs` 補齊開啟方式、在另一窗格開啟、加入書籤列、貼上到此資料夾、複製路徑（`Ctrl+Shift+C`）、在此開啟終端機（資料夾）、內容（`Alt+Enter`）、重新整理與全選（`Ctrl+A`）。
- 測試與文件：`ExplorerTabViewModelTests.cs` 新增原地更新不替換實例與單次 `Reset` 通知單元測試；更新 `Directory.Build.props`（`1.1.3`）、`CHANGELOG.md`、`RELEASE_NOTES.md`。

### 問題與解法
- `D:\TEMP` 背景寫入頻繁更新 `LastWriteTime`（毫秒級變動），先前 `SyncItemsInPlace` 比對 `DateModified` 發現不同後執行 `Items[targetIndex] = desired`，引發 WinUI 3 `ListViewItem` 重建與動畫閃爍 → 改為在既有 `FileSystemItem` 上以 `UpdateMetadataFrom` 原地更新顯示屬性，完全不替換集合項目。
- 進入含大量檔案的目錄時，`Items.Add` 迴圈觸發數百／數千次 `CollectionChanged`，加上主執行緒排序、同步 `DriveInfo` 與 `File.Exists`／`GetThumbnailAsync` 造成短暫停頓 → 改為背景篩選排序、單次 `ReplaceAll` 批次重置、背景擷取縮圖與非同步磁碟空間查詢。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-08 - v1.1.2

### 目標
修正「更多選項」按鈕位置、修復 `D:\` 根目錄捲動至底部時自動跳回頂端的問題，以及消除啟動時視窗先出現在預設位置再跳到上次關閉位置的閃跳現象。

### 變更
- 工具列位置：`MainWindow.xaml` 將「更多選項（`...`）」按鈕移至「加入書籤列」按鈕右側，並將選單對齊方式調整為 `BottomEdgeAlignedLeft`。
- 防止清單捲動回頂端：`ExplorerTabViewModel.cs` 區分同目錄靜默重新整理與跨目錄導覽；當 `FileSystemWatcher` 觸發同目錄更新時，不再閃爍 `IsLoading`、不重建 `FileSystemWatcher` 與麵包屑，並改以 `SyncItemsInPlace` 原地比對增刪移動取代 `Items.Clear()`（若可見項目未異動則完全不觸動集合），同時沿用已載入圖示，徹底解決 `D:\` 根目錄因背景系統／子目錄寫入事件導致捲軸跳回頂端的問題。
- 啟動即套用上次視窗位置與大小：`ISettingsService.cs`、`JsonSettingsService.cs` 新增同步 `Load()`；`MainViewModel.cs` 新增 `PreloadSettings()`；`MainWindow.xaml.cs` 於建構函式（`Window.Activate()` 之前）即先預載設定、套用主題與欄位寬度並執行 `_windowStateService.AttachAndRestore`，開啟後直接呈現於上次關閉前的位置與大小。
- 版本與文件：更新 `Directory.Build.props`（`1.1.2`）、`CHANGELOG.md`、`RELEASE_NOTES.md`。

### 問題與解法
- `D:\` 根目錄背景常有子目錄或系統隱藏目錄（如 `$RECYCLE.BIN`、`System Volume Information`）觸發 `FileSystemWatcher.Changed`，原本 `RefreshAsync()` 直接呼叫 `Items.Clear()` 會重置 `ListView` 的 `ScrollViewer` 捲動位置 → 改為 `SyncItemsInPlace` 原地同步並對無實質變動的更新直接略過。
- 原本在 `RootGrid.Loaded`（`Activate()` 之後）才非同步讀取 `settings.json` 並還原視窗位置，導致視窗先以預設位置顯示再移動 → 改於 `MainWindow` 建構函式內同步預載設定並先呼叫 `AttachAndRestore`。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-08 - v1.1.1

### 目標
依據操作回饋進行 UI／UX 細節打磨：精簡欄位排序顯示、修復設定下拉選單初始顯示、重排主工具列與書籤選單、淡化雙窗格焦點框線並補全清單點擊切換焦點、修正浮動通知透明度與自動消失，以及將最末欄右側區域納入空白處雙擊返回上層。

### 變更
- 欄位排序指示：`ExplorerPaneControl.xaml/.cs` 移除欄位標題的「升冪／降冪」文字，僅保留方向箭頭圖示、強調色與底線指示。
- 設定下拉選單：`MainWindow.xaml.cs` 將「顯示模式」與「主題色彩」`ComboBox` 改以 `ComboBoxItem` 與 `SelectedIndex` 初始化，修正開啟設定視窗時未顯示目前選項的問題。
- 工具列與提示：`MainWindow.xaml`、`Strings/zh-Hant/Resources.resw` 將隱藏檔按鈕提示改為「顯示隱藏檔」；將「加入書籤列」移至隱藏檔按鈕右旁；將「切換右側預覽窗格」移至設定圖示左旁；新增「更多（`...`）」按鈕並將「匯入書籤／匯出書籤」收納至其下拉選單。
- 雙窗格焦點與清單點擊：`Styles/Themes/*.xaml`（5 款主題淺／深色）調淺 `AppActivePaneBorderBrush`；`ExplorerPaneControl.xaml/.cs` 將焦點框線改為 `1 DIP` 並改以 `AddHandler(PointerPressedEvent, ..., handledEventsToo: true)` 及 `GotFocus` 監聽，確保點擊目錄與檔案清單內任意位置皆能切換作用中窗格，並正確依 `ActualTheme` 解析主題筆刷。
- 浮動通知列：`MainWindow.xaml/.cs`、`MainViewModel.cs`、`Styles/Themes/*.xaml` 新增不透明背景（設定 `InfoBarInformationalSeverityBackgroundBrush` 並以不透明 `BannerContainer` 包覆）與 3 秒自動關閉計時器（可防重入與安全釋放）。
- 最末欄右側空白處判定：`ExplorerPaneControl.xaml.cs` 於 `DetailsListView` 命中測試加入欄寬總和判斷，將「大小」欄右側空白區域亦視為空白處，支援雙擊返回上一層、單擊取消選取與右鍵顯示空白區選單。
- 版本與文件：更新 `Directory.Build.props`（`1.1.1`）、`CHANGELOG.md`、`RELEASE_NOTES.md`。

### 問題與解法
- WinUI 3 `ComboBox` 使用 `KeyValuePair<TEnum, string>` 搭配 `SelectedValuePath` 時無法正確顯示預設選取項目 → 改以 `ComboBoxItem` 儲存 `Tag` 並直接指定 `SelectedIndex`。
- `ListView` 內部會將 `PointerPressed` 標記為已處理，導致外層 `UserControl.PointerPressed` 未觸發 → 改用 `AddHandler(UIElement.PointerPressedEvent, ..., handledEventsToo: true)` 攔截。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-08 - v1.1.0

### 目標
修復關閉應用程式當機問題，並補齊版面寬度拖曳記憶、三段排序指示與目錄／檔案排序規則、以及空白處雙擊回到上一層目錄功能。

### 變更
- 關閉當機修復：`App.xaml.cs`、`MainWindow.xaml.cs`、`MainViewModel.cs`、`JsonSettingsService.cs`、`PreviewPaneViewModel.cs`、`ExplorerPaneViewModel.cs`、`ExplorerTabViewModel.cs`。
  - 改於 `AppWindow.Closing` 呼叫同步 `SaveSettingsSync`（`JsonSettingsService.Save` 搭配 `SemaphoreSlim` 防並發寫檔），消除 `Window.Closed` 在 UI 執行緒上呼叫 `GetAwaiter().GetResult()` 造成的死鎖。
  - 為 `PreviewPaneViewModel`、`MainViewModel`、`ExplorerPaneViewModel` 加上 `_disposed` 防重入保護，修正 DI 容器與視窗雙重 `Dispose()` 引發 `ObjectDisposedException` 的當機。
  - 移除 `ExplorerPaneViewModel.Dispose()` 中的 `Tabs.Clear()`，避免關閉視窗期間異動已繫結 `TabView` 的集合。
- 窗格與欄位寬度調整記憶：新增 `Views/Controls/ResizeGrip.cs`、`Models/ColumnWidthsSettings.cs`、`ViewModels/ColumnLayoutViewModel.cs`，更新 `AppSettings.cs`、`MainWindow.xaml/.cs`、`ExplorerPaneControl.xaml/.cs`；支援拖曳調整左側「快速存取」、右側「預覽窗格」及主視窗四個欄位（名稱、修改日期、類型、大小）寬度並即時記憶至 `settings.json`。
- 三段排序指示與目錄／檔案順序：新增 `Models/FileSortDirection.cs`，更新 `ExplorerTabViewModel.cs`、`ExplorerPaneControl.xaml/.cs`、`Strings/zh-Hant/Resources.resw`；點擊欄位依序切換「升冪 → 降冪 → 未排序」，標題列以強調色、箭頭圖示、狀態字樣與底線標示目前排序欄位與方向，並於升冪時目錄排上方、降冪時檔案排上方。
- 空白處操作：`ExplorerPaneControl.xaml/.cs` 區分點擊項目、捲軸與空白處，雙擊空白處（含空資料夾狀態）回到上一層目錄，單擊空白處清除目前選取。
- 測試與文件：更新 `ExplorerTabViewModelTests`、`JsonSettingsServiceTests`、`ExplorerPaneViewModelTests` 與版本號 `1.1.0`、`CHANGELOG.md`、`RELEASE_NOTES.md`。

### 問題與解法
- `CS0509: 'ResizeGrip': 無法衍生自密封類型 'Border'` → WinUI 3 的 `Border` 為 `sealed`，改繼承自 `Grid` 並維持 `ProtectedCursor = InputSystemCursorShape.SizeWestEast`。
- `x:Uid="Column_Name"` 原指向 `Button.Content` 會覆蓋欄位標題內的圖示與狀態文字 → 改於 `Resources.resw` 調整為 `Column_*.Text` 並套用於內層 `TextBlock`。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-08 - v1.0.0

### 目標
建立「mini檔案總管（MiniExplorer）」v1.0.0 初版：以 .NET 10 + WinUI 3 實作類似 Explorer++ 的多頁籤檔案總管，支援雙窗格、緊湊型介面、書籤列（含 JSON 匯入／匯出）、右側預覽窗格、5 款主題與淺／深／跟隨系統顯示模式。

### 變更
- 建置與專案架構：建立 `MiniExplorer.sln`、`Directory.Build.props`、`Directory.Packages.props`、`src/MiniExplorer/MiniExplorer.csproj`、`tests/MiniExplorer.Tests/MiniExplorer.Tests.csproj`，更新 `AGENTS.md` 專案專屬補充。
- `Models/` & `Helpers/`：建立設定、頁籤工作階段、書籤（含匯入／匯出結構）、檔案項目、資料夾樹、預覽資料、麵包屑、位元組格式化與路徑工具，以及 XAML 轉換器。
- `Services/`：實作 `JsonSettingsService`（`%AppData%\MiniExplorer\settings.json` + 書籤 JSON 匯入／匯出）、`FileSystemService`（非同步列舉與節流 `FileSystemWatcher`）、`ShellFileOperationService`（剪貼簿互通、資源回收筒 `SHFileOperationW`、複製／移動／改名／新建）、`FilePreviewService`、`ShellIconService`（系統原生圖示快取）、`ThemeService`、`WindowStateService`（`DisplayArea` 多螢幕邊界防呆）、`LocalizationService`。
- `ViewModels/`：以 `CommunityToolkit.Mvvm` 實作 `MainViewModel`、`ExplorerPaneViewModel`、`ExplorerTabViewModel`、`FolderTreeViewModel`、`BookmarksBarViewModel`、`PreviewPaneViewModel`、`SettingsViewModel`。
- `Assets/`、`Strings/zh-Hant/`、`Styles/`、`Views/`：產生多解析度 `AppIcon.ico`／`AppIcon.png`，建立繁體中文 `Resources.resw`、緊湊樣式 `CommonStyles.xaml`、5 款獨立淺深色主題字典，以及 `MainWindow`、`ExplorerPaneControl`、`PreviewPaneControl`。
- `tests/MiniExplorer.Tests/`：新增 15 項 xUnit 單元測試並驗證 `dotnet build`（0 警告 0 錯誤）與 `dotnet test` 全數通過。
- 文件：建立 `README.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`。

### 問題與解法
- `NETSDK1135: SupportedOSPlatformVersion 10.0.22000.0 不得高於 TargetPlatformVersion 10.0.19041.0` → .NET 10 SDK 強制 `SupportedOSPlatformVersion <= TargetPlatformVersion`，將 `Directory.Build.props` 的 `TargetFramework` 提升為 `net10.0-windows10.0.22000.0` 以對應 Windows 11 最低平台。
- `MVVMTK0045`（WinRT AOT 相容性警告視為錯誤）與 `MVVMTK0034` → 將全部 `[ObservableProperty]` 私有欄位改為 C# `partial` 屬性宣告，並在載入設定時以旗標防重入，消除所有編譯器警告。
- `MainWindow.g.cs` `CS1503`（`Window` 非 `FrameworkElement`，無法在 `Window` 層級 `{x:Bind}` 使用 `Converter={StaticResource ...}`）→ 改於 `MainWindow.xaml.cs` 的 `UpdateLayoutColumns()` 直接切換右窗格與預覽窗格之 `Visibility`。
- `MVVMTK0007`（`CloseTab` 回傳 `bool` 不符 `[RelayCommand]` 簽章）→ 移除 `CloseTab` 上的 `[RelayCommand]` 屬性，由事件處理與單元測試直接呼叫。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 尚未於實機桌面互動執行完整 GUI 手動驗收清單（已通過編譯與 15 項單元測試）。

---

## 2026-11-23 - v1.0.0

### 目標
調整共用開發規範：UI 改為 WinUI 3／WPF 二選一、App 圖示與視窗狀態列為必做、平台提高為 Windows 11 以上。

### 變更
- `AGENTS.md`：技術基線 UI 改為 WinUI 3（建議）／WPF 二選一，平台改 Windows 11（build 22000）以上。
- `AGENTS.md`：專案結構、程式碼規範、共用界面補上 WPF 對照（.resx、DynamicResource、NavigationView 替代、WindowChrome 等）。
- `AGENTS.md`：第 5 章拆為「必要／選用」，App 圖示與視窗狀態改為必做並補兩框架作法。
- `AGENTS.md`：`TargetPlatformMinVersion` 改 `10.0.22000.0`，TFM 維持 `net10.0-windows10.0.19041.0`；發佈指令分 WinUI 3／WPF。
- `AGENTS.md`：專案專屬補充新增 UI 框架與最低平台欄位。

### 問題與解法
- 無。

### 待辦／已知限制
- 尚未建立實際專案驗證兩框架範本。
