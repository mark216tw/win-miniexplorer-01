# 系統設計文件

本文件說明 **mini檔案總管（MiniExplorer）** 的設計目標、使用情境、模組設計、資料模型、
互動設計與非功能需求。技術分層與資料流請參閱 [系統架構](ARCHITECTURE.md)，操作方式請
參閱 [使用指南](USER_GUIDE.md)。

## 1. 設計目標

1. **高效率瀏覽**：以緊湊介面與高資訊密度，讓使用者單一畫面看到更多檔案。
2. **多工導覽**：多頁籤與 1～3 窗格並存，適合跨資料夾比對與搬移。
3. **熟悉的操作**：沿用 Windows 檔案總管的剪貼簿、快捷鍵與右鍵語彙，降低學習成本。
4. **本機優先與隱私**：不連網、不收集資料，設定全部留在本機。
5. **可維護**：MVVM 分層、服務化系統整合、可單元測試的核心邏輯。

## 2. 使用情境（Use Cases）

| 編號 | 情境 | 主要流程 |
| --- | --- | --- |
| UC-1 | 同時瀏覽多個資料夾 | 建立多頁籤，或循環開啟 1～3 窗格，各自導覽 |
| UC-2 | 跨資料夾搬移檔案 | 多窗格模式下拖放或右鍵「在另一窗格」操作 |
| UC-3 | 快速存取常用路徑 | 加入書籤列，或使用左側快速存取／磁碟樹 |
| UC-4 | 檢視檔案內容 | 選取檔案，於右側預覽窗格查看圖片或文字 |
| UC-5 | 大量檔案中找檔 | 使用即時篩選與欄位三段排序 |
| UC-6 | 個人化外觀 | 切換顯示模式與 10 款主題，設定自動保存 |
| UC-7 | 跨裝置或備份書籤 | 匯出／匯入 JSON 書籤 |
| UC-8 | 回到上次工作狀態 | 重新啟動後還原頁籤、路徑與視窗位置 |

## 3. 介面設計

### 3.1 版面配置

```
┌───────────────────────────────────────────────────────────────┐
│ 標題列（圖示 + 名稱）                              ─  □  ✕     │
├───────────────────────────────────────────────────────────────┤
│ 工具列：＋ ↺ │ 窗格 檢視 隱藏 書籤 │ 匯入 匯出 │ 預覽 偏好設定 │
├───────────────────────────────────────────────────────────────┤
│ 書籤列：[桌面] [文件] [下載] …                                 │
├──────────┬────────────────────────────────────┬───────────────┤
│ 快速存取  │ 頁籤列                               │               │
│ 本機磁碟  ├────────────────────────────────────┤   預覽窗格    │
│          │ 導覽 麵包屑／路徑列        篩選框     │  （選用）     │
│ （可拖曳  ├────────────────────────────────────┤               │
│   寬度）  │ 名稱 │ 修改日期 │ 類型 │ 大小       │               │
│          ├────────────────────────────────────┤               │
│          │ 檔案清單（詳細資料／縮圖）            │               │
├──────────┴────────────────────────────────────┴───────────────┤
│ 狀態列：共 N 個項目 / 已選取 …                 磁碟可用空間     │
└───────────────────────────────────────────────────────────────┘
```

- 間距以 4 DIP 為倍數；卡片圓角 8、緊湊元素圓角 4；清單列高 24 DIP（縮圖格 82×84 DIP）。
- 主工具列高 32 DIP、狀態列高 24 DIP、書籤列精簡高度；工具列圖示為 16 DIP，所有工具列按鈕靠左排列，窗格按鈕以數字顯示目前為 1～3 窗格。
- 「偏好設定」對話框整合顯示模式、主題色彩、字型大小、隱藏檔、清單顯示欄位、右鍵選單系統選項與關於資訊；關於資訊包含 App 圖示、版本、授權與隱私說明。
- 瀏覽窗格最多三個，依 1 → 2 → 3 → 1 循環顯示，預設等寬分配，可拖曳相鄰窗格間隔調整寬度並記憶比例；所有窗格共用一條頁籤列，各窗格顯示其中不同的頁籤，多窗格時導覽列右側提供關閉窗格按鈕。
- 按住 `Ctrl` 滾動滑鼠滾輪可即時調整介面字型大小（10～22 pt）。
- 左側欄寬預設 204 DIP（140–480 可調）；預覽窗格預設 280 DIP（180–640 可調）。
- 欄位寬度（名稱／修改日期／類型／大小）可拖曳調整並記憶；欄位順序可拖曳重排，
  欄位可於標題右鍵或偏好設定顯示／隱藏（名稱固定顯示），所有窗格同步並記憶。
- App 圖示採簡化暖橘色資料夾造型。

### 3.2 視覺與主題

- 10 款主題：經典藍、黃色護眼、森林綠、暮色紫、中性灰、櫻花粉、海洋青、日落橘、
  緋紅焰、午夜靛。
- 每款主題同時提供淺色與深色兩組 `ThemeDictionaries`。
- 顯示模式（跟隨系統／淺色／深色）與主題色彩彼此獨立。
- 所有顏色以 `ThemeResource` 引用，切換即時生效。

### 3.3 狀態設計

| 狀態 | 呈現方式 |
| --- | --- |
| 載入中 | 清單中央 `ProgressRing` |
| 空資料夾 | 中央提示「這個資料夾是空的」 |
| 載入錯誤 | 頂部 `InfoBar` 顯示錯誤訊息 |
| 操作結果 | 底部浮動 `InfoBar` 提示，3 秒自動消失 |
| 未選取預覽 | 「選取檔案以檢視預覽與詳細資訊」 |
| 不支援預覽 | 「此檔案類型不支援即時預覽」 |

### 3.4 無障礙

- 可點擊元素設定 `AutomationProperties.Name`。
- 圖示按鈕提供 `ToolTipService.ToolTip`。
- 使用 WinUI 原生控制項（`TabView`、`TreeView`、`ListView`）以取得鍵盤與輔助技術支援。

## 4. 模組設計

### 4.1 頁籤（ExplorerTabViewModel）

- 狀態：`CurrentPath`、`EditablePath`、`Title`、`IsLocked`、`FilterText`、
  `SortColumn`、`SortDirection`、`ViewMode`、`IsLoading`、`IsEmpty`、`HasError`、
  `CanGoBack`／`CanGoForward`／`CanGoUp`、選取統計。
- 導覽歷史使用兩個 `Stack<string>`（back／forward），於載入成功後才互推。
- 每次載入建立新的 `CancellationTokenSource`，取消前一輪工作避免競態。
- 排序三段切換：升冪 → 降冪 → 未排序。
  - 升冪：目錄優先，其次依欄位遞增。
  - 降冪：檔案優先，其次依欄位遞減。
  - 未排序：保留列舉順序。
- 每目錄排序記憶：導覽至目錄時自 `DirectorySortService` 取得該目錄的排序偏好，
  使用者變更排序時寫回並持久化至設定檔。

### 4.2 窗格（ExplorerPaneViewModel）

- `Tabs` 為各窗格共用，`SelectedTab` 為該窗格顯示的頁籤；每個顯示中的窗格固定有一個頁籤。
- `_recentlyClosedPaths` 記錄關閉路徑，支援復原。
- 鎖定頁籤不可關閉，並以圖示標示。
- 匯出／還原工作階段（`TabSessionState`：Path + IsLocked）。

### 4.3 檔案操作（IFileOperationService）

| 操作 | 實作重點 |
| --- | --- |
| 複製 | `IFileOperation`（系統進度、取消、衝突對話框），先偵測避免複製到自身子目錄 |
| 移動 | `IFileOperation`；移到原資料夾時不動作 |
| 改名 | 驗證檔名；僅大小寫變更時以暫存名中繼 |
| 刪除 | `IFileOperation` 送至資源回收筒，無法回收時由系統先詢問；永久刪除由本程式先行確認 |
| 貼上 | 由剪貼簿 `StorageItems` 與 `RequestedOperation` 判斷複製或移動 |
| 建立複本 | 於同資料夾產生不重複名稱的複本 |
| 壓縮 | 將選取項目壓縮為 ZIP（`CompressToZipAsync`） |
| 解壓縮 | 解壓縮 ZIP 至指定資料夾，並檢查輸出路徑避免 Zip-Slip |
| 系統管理員執行 | 以 `runas` 動詞啟動執行檔 |
| 內容 | `ShellExecuteExW` 以 `properties` 動詞開啟系統屬性視窗 |
| 終端機 | 優先 `wt.exe -d <path>`，失敗改用 PowerShell |

複製／移動遇同名項目時由系統對話框詢問；於同一資料夾複製、新增與解壓縮時，以
`PathHelper.EnsureUniquePath` 產生不重複名稱。

### 4.4 設定服務（ISettingsService）

- 檔案：`%AppData%\MiniExplorer\settings.json`。
- 序列化：`System.Text.Json`、camelCase、列舉字串、縮排輸出。
- 寫入：先寫 `.tmp` 再覆寫，搭配 `SemaphoreSlim` 序列化並發寫入。
- 讀取失敗：備份損毀檔並回退預設設定（含桌面、文件、下載預設書籤）。
- 關閉時使用同步 `Save`，避免 UI 執行緒死鎖。

### 4.5 主題服務（IThemeService）

- 依主題替換 `Application.Resources.MergedDictionaries` 中的主題字典。
- 切換前先設相反 `ElementTheme`、再設目標主題，強制重新評估 `ThemeResource`。
- 跟隨系統時訂閱 `UISettings.ColorValuesChanged`，於 UI 執行緒重新套用。

### 4.6 視窗狀態（IWindowStateService）

- 還原時以 `DisplayArea.GetFromRect(..., Nearest)` 取得對應螢幕工作區，
  將位置夾在可視範圍內，避免出現在螢幕外。
- 最大化時保存「還原前」的一般大小，供下次還原。
- 最小寬高 800×560。

### 4.7 目錄排序服務（IDirectorySortService）

- 以正規化後的目錄路徑為鍵（不分大小寫、去除結尾分隔符），維護
  `DirectorySortPreference`（欄位＋方向）。
- `GetSortPreference` 回傳副本、`SetSortPreference` 於變更時觸發 `PreferenceChanged`，
  由 `MainViewModel` 觸發設定儲存。
- `Load`／`Export` 與 `AppSettings.DirectorySortPreferences` 對接，達成跨啟動還原。

### 4.8 Shell 右鍵選單服務（IShellContextMenuService）

- 透過 `IShellFolder`、`IContextMenu`／`IContextMenu2`／`IContextMenu3` 與
  `SetWindowSubclass` 顯示 Windows 原生右鍵選單，支援第三方 Shell 擴充。
- 提供項目選單（`ShowContextMenu`）與背景選單（`ShowBackgroundContextMenu`），
  失敗時回退為程式內建選單。

## 5. 資料模型

### 5.1 檔案項目（FileSystemItem）

| 欄位 | 說明 |
| --- | --- |
| `Name`／`FullPath` | 名稱與完整路徑（init） |
| `IsDirectory`／`IsHidden` | 是否資料夾／隱藏 |
| `Extension`／`TypeDisplayName` | 副檔名與類型顯示名稱 |
| `SizeBytes`／`SizeDisplay` | 大小與格式化字串 |
| `DateModified`／`DateModifiedDisplay` | 修改時間與顯示字串 |
| `Icon` | 延遲載入的系統圖示 |
| `ItemOpacity` | 隱藏項目淡化（0.55） |

`IsHidden`、`Size*`、`DateModified*` 為可觀察屬性，並提供 `UpdateMetadataFrom`
供原地同步更新。

### 5.2 書籤（BookmarkItem）與匯出文件

- `BookmarkItem`：`Id`、`Name`、`Path`。
- `BookmarkExportDocument`：`SchemaVersion`（目前 1）、`ExportedAt`、`Bookmarks`。
- 匯入模式：`Merge`（去重合併）／`Replace`（去重取代）。
- 匯入結果：`ImportedCount`、`SkippedDuplicateCount`、`ResultingBookmarks`。

### 5.3 工作階段（TabSessionState）

- `Path`：頁籤最後路徑。
- `IsLocked`：是否鎖定。
- 還原時略過不存在路徑；若全部無效則開啟預設起始資料夾。

### 5.4 每目錄排序（DirectorySortPreference）

- `Column`：`Name`／`DateModified`／`Type`／`Size`。
- `Direction`：`Ascending`／`Descending`／`None`。
- 以 `Dictionary<string, DirectorySortPreference>` 儲存於 `AppSettings`，
  路徑鍵經 `DirectorySortService.NormalizePath` 正規化。

### 5.5 設定結構（AppSettings）

見 [系統架構 §7](ARCHITECTURE.md#7-設定與資料模型)。

## 6. 互動與行為設計

- **頁籤**：可拖曳排序、鎖定、複製、關閉其他、雙擊回上一層目錄；至少保留一個。
- **欄位標題**：可拖曳重排、右鍵切換顯示欄位；分隔線常駐顯示。
- **空白處**：雙擊回上一層、單擊取消選取、右鍵開啟系統背景選單（`Shift`＋右鍵為 App 選單）；
  最末欄右側空白亦視為空白處；按住滑鼠左鍵拖曳可框選（支援 `Ctrl`／`Shift` 與邊緣自動捲動）。
- **焦點**：點擊任一窗格清單即切換作用中窗格（以 `handledEventsToo` 攔截）。
- **提示橫幅**：不透明背景、避免受底層干擾、3 秒自動關閉。
- **破壞性操作**：永久刪除需二次確認，預設按鈕為「取消」。

## 7. 非功能需求

### 7.1 效能

- 目錄列舉、篩選、排序、圖示與縮圖擷取、磁碟空間查詢皆於背景執行。
- 清單以單次 `Reset` 批次更新；同目錄更新以原地屬性更新避免重建與閃爍。
- 圖示快取上限 512 筆，超過即清空重建；一般副檔名以副檔名為快取鍵。
- 監控事件以 400 ms 防抖，降低頻繁寫入造成的重複整理。

### 7.2 可靠性

- 設定原子寫入與損毀備份。
- 取消權杖避免導覽競態。
- `Dispose` 具幂等性，避免 DI 容器與視窗重複釋放造成當機。
- Shell 呼叫失敗時記錄並以提示回報，不使應用程式崩潰。

### 7.3 安全性與隱私

- 純本機運作，無網路、無遙測。
- 以目前使用者權限執行，不自動提權。
- 書籤 JSON 僅解析資料，不執行內容。

### 7.4 可維護性與擴充性

- 服務以介面抽象（`IFileSystemService`、`IThemeService` 等），便於替換與測試。
- 新增主題只需加入 `Styles/Themes/*.xaml` 並在 `ThemeService` 與 `AppThemePreset` 註冊。
- 新增檢視模式可擴充 `FileViewMode` 與對應控制項。
- 在地化透過 `Strings/zh-Hant/Resources.resw` 與 `LocalizationService`。

## 8. 版本與發行設計

- 版本集中於 `Directory.Build.props`（`Version`／`AssemblyVersion`／`FileVersion`）。
- 採語意化版本 `主.次.修`；功能變更遞增版本。
- 發行為 x64 與 ARM64 非 Self-Contained 可攜 zip（需對應架構的 .NET 10 Desktop Runtime）。
- 提供原始碼、`CHANGELOG.md`、`RELEASE_NOTES.md` 與 `docs/DEV_LOG.md`。

## 9. 已知限制與後續方向

- 僅支援 Windows 11（x64／ARM64）。
- 預覽僅限圖片與純文字／程式碼。
- 尚未支援多分頁群組、壓縮檔瀏覽、網路磁碟特殊處理等進階功能。
- 可考慮加入：最近使用路徑、快速搜尋遞迴、可自訂快捷鍵、拖曳分頁跨窗格。
