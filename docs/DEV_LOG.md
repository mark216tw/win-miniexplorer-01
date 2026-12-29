# 開發紀錄

最新紀錄放最上面。每次開發工作都要更新，不要事後補寫。

---

## 2026-12-29 - v1.11.2

### 目標
改善穩定性：離線路徑卡住介面、清單不更新、資料夾移動／刪除受阻、大資料夾篩選與超大圖片。

### 變更
- `ExplorerPaneViewModel.cs`：路徑檢查移到背景；還原時不檢查路徑，以 `SessionPath` 保存尚在載入的頁籤。
- `ExplorerTabViewModel*.cs`：首次載入失敗仍停在該路徑供重試；載入中收到的監看事件改為載入後再重整；大資料夾篩選延遲 200ms。
- `FileSystemService.cs`：監看延遲重整最長 2 秒；新增 `IDirectoryWatchGate` 暫停監看。
- `ShellFileOperationService*.cs`：移動、刪除、復原移動前暫停監看。
- `FilePreviewService.cs`、預覽窗格：圖片超過 50 MB 不載入。
- 版本 `1.11.2`。新增 `ReliabilityTests`。

### 問題與解法
- 監看事件改為最長 2 秒重整後，大資料夾的載入可能一直被下一次重整取消 → 載入中只記旗標，完成後再重整一次。

### 待辦
- 未實機驗證：離線網路磁碟的啟動還原、超大圖片提示畫面、下載中的清單更新。

---

## 2026-12-29 - v1.11.1

### 目標
原地重新命名時，點空白處要套用已輸入的名稱。

### 變更
- `ExplorerPaneControl.InlineRename.cs`：新增 `CommitInlineRenameOnOutsidePress`，指標按下輸入框以外的位置即提交。
- `MainWindow.Input.cs`：在根層級指標事件呼叫，涵蓋三個窗格。
- 版本 `1.11.1`。

### 問題與解法
- 點清單空白處會清除選取，選取變更處理把重新命名當成取消；空白處又不取得焦點，`LostFocus` 來不及提交 → 改在指標按下時提交。
- 在清單內點擊提交時，改名後的項目不重新選取，避免蓋掉使用者新的選取。

### 待辦
- 未實機驗證點擊行為。
- 編輯中用滾輪捲動清單仍會取消改名。

## 2026-12-29 - v1.11.0

### 目標
修正重新命名失效；清單空白處顯示系統選單；整理工具列、頁籤列與路徑列。

### 變更
- `ExplorerPaneControl.ContextMenu.cs`：空白處右鍵走系統背景選單；`貼上` 由 App 執行。
- `MainWindow.FileOperations.cs`／`Navigation.cs`：系統選單的「重新命名」由 App 執行；改資料夾名稱（含復原）時，內部頁籤先放開監看再跟到新路徑。
- `FolderTreeViewModel.Rename`、`PathHelper.IsSameOrInside`（新增 `PathHelperTests`）。
- `MainWindow.xaml`：標題左移、移除分隔線、書籤按鈕移位、頁籤列右鍵選單；路徑列重新整理改為復原。
- 版本 `1.11.0`。

### 問題與解法
- 資料夾樹的系統選單「重新命名」沒反應 → Shell 需要檔案檢視才能改名，改由 App 開對話框。
- 資料夾改名「存取被拒」→ `FileSystemWatcher` 監看子資料夾時，Windows 不允許改上層名稱。
- 路徑列復原圖示與工具列重開頁籤圖示相同 → 重開頁籤改用時鐘圖示。

### 待辦
- 移動、刪除資料夾時，停在子資料夾的頁籤監看仍可能造成失敗（未處理、未驗證）。
- 系統背景選單沒有「檢視／排序／重新整理」，需用 `Shift`＋右鍵。
- 系統背景選單的「貼上」未實機驗證。

## 2026-12-29 - v1.10.0

### 目標
依介面與功能檢視的建議改善七項：刪除復原、跨窗格快捷鍵、中鍵開新頁籤、右鍵選單偏好、工具列併入標題列、資料夾樹拖放、子資料夾搜尋。

### 變更
- `MainWindow.FileOperations.cs`：系統選單的「刪除」改由 App 執行，可用 `Ctrl+Z` 復原。
- `MainWindow.Input.cs`：`F6`／`Shift+F6` 複製／移動到另一窗格，`Ctrl+Shift+F` 子資料夾搜尋。
- 清單與資料夾樹的目錄支援中鍵開新頁籤。
- 偏好設定新增「右鍵預設開啟」（系統選單／App 選單）。
- `MainWindow.xaml`：工具列併入標題列。
- 資料夾樹支援拖放。
- `ExplorerTabViewModel.Search.cs`（新增）、`FileSystemService.SearchAsync`：含子資料夾搜尋，上限 5000 筆，可停止；結果附相對位置，可「開啟所在資料夾」。
- 版本 `1.10.0`。新增 `SubfolderSearchTests`。

### 問題與解法
- `TreeView` 上的 `TreeViewItem` 不是實際的放下目標（事件來源是 `TreeView`，且收不到 `DragOver`）→ 放下目標改設在每列內容的 `StackPanel`。
- 快速切換頁籤時顯示「同步資料夾樹失敗」→ 忽略被新導覽取消的同步。
- 搜尋結果可能分屬不同資料夾，系統選單只能處理同一層 → 這種多選只開 App 選單。

### 待辦
- 未實機驗證：`Ctrl+Shift+F`（測試機上可能被其他程式註冊為全域快捷鍵）、資料夾樹的中鍵與系統選單刪除、搜尋的「停止」與「開啟所在資料夾」、拖曳標題列移動視窗。
- 首次開啟系統選單需載入第三方擴充，可能延遲數秒。

---

## 2026-12-29 - v1.9.0

### 目標
頁籤列改為多窗格共用；「新增頁籤」工具列按鈕改為各窗格的「新增」目錄與文件選單；右鍵直接開系統選單。

### 變更
- `ViewModels/TabCollectionViewModel.cs`（新增）、`ExplorerPaneViewModel.cs`、`MainViewModel*.cs`：共用頁籤；點他窗格顯示中的頁籤時互換。
- `Models/AppSettings.cs`：新增 `Tabs`；舊的各窗格頁籤只讀取並合併。
- `Views/MainWindow.xaml`、`MainWindow.Tabs.cs`（新增）：共用頁籤列；`ExplorerPaneControl`：「新增」選單、關閉窗格按鈕移至導覽列。
- 右鍵：項目與側邊欄目錄開系統選單，`Shift`＋右鍵開 App 選單；「重新命名」與資料夾「開啟」由 App 執行。清單空白處維持 App 選單。
- `Assets/Templates/`：空白 `.docx`／`.xlsx`／`.pptx`（內嵌資源，不含作者資訊）。
- 移除跨窗格拖曳頁籤（`AdoptTabAsync`）。版本 `1.9.0`。

### 問題與解法
- `Window` 內的 `DataTemplate` 不能用 `x:Bind` 搭配轉換器 → 改用 `{Binding}`。
- 設了 `ContextFlyout` 的 `TreeViewItem` 收不到 `ContextRequested` → 改用 `AttachedFlyout`。

### 待辦
- 系統選單的「刪除」由 Windows 執行，不在 `Ctrl+Z` 復原紀錄內。
- 首次開啟系統選單需載入第三方擴充，可能延遲數秒。
- 拖曳頁籤排序與檔案拖到頁籤上，尚未實機驗證。

---

## 2026-12-27 - v1.8.13

### 目標
修正雙擊 `.bat` 等檔案時，啟動後的工作目錄未指向檔案所在目錄的問題。

### 變更
- `Services/ShellFileOperationService.Shell.cs`：`OpenItem` 與 `RunAsAdministrator` 設定 `ProcessStartInfo.WorkingDirectory`（新增 `GetWorkingDirectory`）。
- `Directory.Build.props`：版本遞增至 `1.8.13`。

### 問題與解法
- `ProcessStartInfo` 未指定 `WorkingDirectory`，`ShellExecute` 會沿用 `MiniExplorer` 處理序的目前目錄 → 明確帶入檔案所在目錄。

### 待辦
- `cmd.exe` 若以系統管理員身分（UAC 提權）執行，Windows 預設仍會切回 `System32`，屬於作業系統行為。

---

## 2026-12-25 - v1.8.12

### 目標
拖曳到不能放下的目錄時，不要殘留上一個目標的提示訊息。

### 變更
- `Views/FileDragDrop.cs`：拒絕放下時一併清除並隱藏提示文字；新增 `Reject`。
- `Views/MainWindow.xaml`、`MainWindow.Navigation.cs`：根容器接手沒有任何放下目標處理的拖曳，清除提示。
- `Directory.Build.props`：版本遞增至 `1.8.12`。

### 問題與解法
- 提示文字只在可放下時設定，移到不可放下的目標時沿用舊值 → 每次 `DragOver` 都更新。

### 待辦
- 已通過 `dotnet build`；拖曳提示的實際畫面尚待人工確認。

---

## 2026-12-25 - v1.8.11

### 目標
拖曳時原始的目錄／檔案列不要位移。

### 變更
- `Styles/CommonStyles.xaml`：`CompactListViewItemStyle` 改用自訂 `ControlTemplate`（背景、選取指示條與內容），不含按下／拖曳動畫。
- `Directory.Build.props`：版本遞增至 `1.8.11`。

### 問題與解法
- 推測位移來自預設 `ListViewItemPresenter` 內建動畫（未能以截圖直接觀察） → 改用不含該元件的範本。

### 待辦
- 拖曳時是否仍位移尚待人工確認；縮圖檢視未調整。

## 2026-12-25 - v1.8.10

### 目標
修正拖曳時原始的目錄／檔案列閃爍。

### 變更
- `ExplorerPaneControl.DragDrop.cs`：新增 `RenderDragImageAsync`，分別算圖要保留的欄位再拼接，不再變更畫面上列的透明度。
- `Directory.Build.props`：版本遞增至 `1.8.10`。

### 問題與解法
- v1.8.9 在算圖期間把原列的日期與大小暫時設為透明，畫面上看得到閃爍 → 改為完全不修改原列。

### 待辦
- 閃爍是否消除與拖曳預覽外觀尚待人工確認。

## 2026-12-25 - v1.8.9

### 目標
拖曳目錄或檔案時，拖曳預覽不顯示修改日期與大小（取代 v1.8.7 已還原的做法）。

### 變更
- `ExplorerPaneControl.DragDrop.cs`：新增 `OnRowDragStarting`，以 `RenderTargetBitmap` 產生不含日期與大小的列影像，透過 `DragUI.SetContentFromSoftwareBitmap` 指定為拖曳預覽。
- `ExplorerPaneControl.Columns.cs`：於 `OnDetailsListViewContainerContentChanging` 為清單列掛上 `DragStarting`。
- `Directory.Build.props`：版本遞增至 `1.8.9`。

### 問題與解法
- v1.8.7 只在 `DragItemsStarting` 調整欄位透明度，時機依賴系統擷取快照，且清單原列在拖曳期間一直缺欄位 → 改為自行產生影像，欄位僅在算圖瞬間隱藏。
- 以 `dotnet build -o` 指定輸出資料夾時不會帶出 XAML 資源，程式啟動即失敗 → 使用預設輸出資料夾。

### 待辦
- 已確認產生的影像只含圖示與名稱；螢幕上的實際拖曳外觀與多選拖曳尚待人工確認。

## 2026-12-25 - v1.8.8

### 目標
還原 v1.8.7「拖曳時不顯示修改日期與大小」的調整，保留多窗格獨立欄寬。

### 變更
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.DragDrop.cs`：移除 `HideDraggedRowMetadata`、`RestoreDraggedRowMetadata` 與 `_dragHiddenMetadataElements`。
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.xaml.cs`：移除 `Unloaded` 中的 `RestoreDraggedRowMetadata()` 呼叫。
- `Directory.Build.props`：版本遞增至 `1.8.8`。

### 問題與解法
- 無。

## 2026-12-25 - v1.8.7

### 目標
1. 拖曳目錄或檔案時，拖曳預覽不要顯示修改日期與大小（保留名稱、圖示與「移動到／複製到」提示）。
2. 多窗格模式下，拖曳調整欄位寬度時各窗格彼此獨立、不再連動。

### 變更
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.DragDrop.cs`：於 `OnFileDragItemsStarting` 暫時將被拖曳列中 `DateModified` 與 `Size` 欄位的 `Opacity` 設為 `0`（不影響版面寬度），並於 `OnFileDragItemsCompleted` 還原。
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.xaml.cs`：新增 `Unloaded` 時還原被隱藏欄位透明度；每個 `ExplorerPaneControl` 於 `InitializeComponent()` 前建立獨立的 `_rowColumnLayout` 並註冊至 `Resources["PaneColumnLayout"]`，與外部傳入的 `ColumnLayout` 同步。
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.xaml`：欄位標頭可見性與明細列 `DataTemplate` 改綁定 `{StaticResource PaneColumnLayout}`。
- `src/MiniExplorer/Models/AppSettings.cs`：新增 `RightPaneColumnWidths` 與 `ThirdPaneColumnWidths`（向下相容既有 `ColumnWidths`）。
- `src/MiniExplorer/ViewModels/MainViewModel.cs`、`MainViewModel.StatusAndSettings.cs`：新增 `RightColumnLayout` 與 `ThirdColumnLayout`，載入與儲存時各自獨立持久化。
- `src/MiniExplorer/Views/MainWindow.xaml`：右側與第三窗格分別綁定 `RightColumnLayout` 與 `ThirdColumnLayout`。
- `src/MiniExplorer/Views/MainWindow.SettingsDialog.cs`：偏好設定中切換欄位顯示時同步套用至三個窗格的 `ColumnLayout`。
- `Directory.Build.props`：版本遞增至 `1.8.7`。

### 問題與解法
- WinUI 3 `DetailsListView` 的拖曳預覽會直接擷取 `ListViewItem` 的視覺快照，因此僅靠 `DragUIOverride` 無法單獨隱藏部分欄位 → 改在 `OnFileDragItemsStarting` 暫時將該列的 `DateModified`／`Size` 元素透明度設為 `0`，拖曳結束後還原。
- 多窗格原本共用單例 `SharedColumnLayout` 資源與 `ViewModel.ColumnLayout` → 改為每窗格獨立實例，並透過控制項區域 `Resources["PaneColumnLayout"]` 供 `ItemTemplate` 綁定。

## 2026-12-25 - v1.8.6

### 目標
1. 加回拖曳時顯示的「移動到／複製到」文字、縮圖與動作圖示。
2. 按下 F5 或重新整理時，加上明顯的動畫回饋。

### 變更
- `src/MiniExplorer/Views/FileDragDrop.cs`：`Over` 恢復 `IsContentVisible = true`、`IsGlyphVisible = true`、`IsCaptionVisible = true`，並恢復 `Caption = "{移動到|複製到}「<目標>」"`。
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.xaml`：於重新整理按鈕圖示加上 `RefreshIcon` 與 `RotateTransform`（`RefreshIconRotate`）。
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.xaml.cs`：新增 `RefreshAsync()` 與 `PlayRefreshAnimation()`（圖示 360° 旋轉 360ms + `FileListArea` 透明度 0.45 → 1.0 脈衝 220ms）。
- `src/MiniExplorer/Views/MainWindow.Input.cs`、`ExplorerPaneControl.ContextMenu.cs`：F5 快捷鍵與右鍵選單重新整理改呼叫 `RefreshAsync()`。
- `Directory.Build.props`：版本遞增至 `1.8.6`。

### 問題與解法
- 無。

## 2026-12-25 - v1.8.5

### 目標
1. 拖曳目錄或檔案時，拖曳預覽只顯示名稱，不顯示日期、類型、大小、圖示或「移動到／複製到」等其他資訊。
2. 拆分超過 800 行的大型 `.cs` 檔案為職責清楚的 `partial` 檔案（全專案所有 `.cs` 檔壓至 650 行以內）。

### 變更
- `src/MiniExplorer/Views/FileDragDrop.cs`：`Over` 透過 `DragUIOverride` 關閉 `IsContentVisible` 與 `IsGlyphVisible`，`Caption` 僅顯示拖曳項目名稱（多選時顯示「`<名稱>` 等 N 個項目」）。
- 拆分 `ExplorerPaneControl.xaml.cs`（2122 → 647 行）：`ExplorerPaneControl.Columns.cs`、`ExplorerPaneControl.Selection.cs`、`ExplorerPaneControl.InlineRename.cs`。
- 拆分 `MainWindow.xaml.cs`（1954 → 526 行）：`MainWindow.FileOperations.cs`、`MainWindow.Archive.cs`、`MainWindow.Navigation.cs`、`MainWindow.Input.cs`。
- 拆分 `MainWindow.SettingsDialog.cs`（883 → 481 行）：`MainWindow.SystemContextMenuDialog.cs`。
- 拆分 `ShellContextMenuService.cs`（1017 → 538 行）：`ShellContextMenuService.Session.cs`、`ShellContextMenuService.Interop.cs`。
- 拆分 `ShellFileOperationService.cs`（861 → 522 行）：`ShellFileOperationService.Shell.cs`。
- 拆分 `MainViewModel.cs`（959 → 565 行）：`MainViewModel.StatusAndSettings.cs`。
- 拆分 `ExplorerTabViewModel.cs`（864 → 580 行）：`ExplorerTabViewModel.Items.cs`。
- `Directory.Build.props`：版本遞增至 `1.8.5`。

### 問題與解法
- 無。

## 2026-12-25 - v1.8.4

### 目標
移除書籤列名稱前面的目錄圖示。

### 變更
- `src/MiniExplorer/Views/MainWindow.xaml`：移除 `BookmarksBarBorder` 項目範本內的 `FontIcon`（`&#xE8B7;`）及外層 `StackPanel`，僅保留書籤名稱 `TextBlock`。
- `Directory.Build.props`：版本遞增至 `1.8.4`。

### 問題與解法
- 無。

## 2026-12-25 - v1.8.3

### 目標
在目錄檔案清單上方的頁籤名稱前面增加顯示目錄圖示。

### 變更
- `src/MiniExplorer/Views/Controls/ExplorerPaneControl.xaml`：於 `PaneTabView` 的 `TabItemTemplate` 標題列 `TextBlock` 前方加入 `FontIcon`（`&#xE8B7;`，樣式與書籤列一致）。
- `Directory.Build.props`：版本遞增至 `1.8.3`。

### 問題與解法
- 無。

## 2026-12-25 - v1.8.2

### 目標
將「左側樹跟隨目前資料夾」與「磁碟清單自動更新」拆分為兩個獨立偏好設定選項（前者預設關閉，後者預設開啟）。

### 變更
- `src/MiniExplorer/Models/AppSettings.cs`：新增 `AutoSyncTreeToFolder`（預設 `false`）與 `AutoRefreshDrives`（預設 `true`）。
- `src/MiniExplorer/ViewModels/SettingsViewModel.cs`：新增對應可觀察屬性，變更時觸發 `SettingsChanged` 並由 `LoadFrom` 載入。
- `src/MiniExplorer/ViewModels/MainViewModel.cs`：`CreateSettingsSnapshot` 儲存兩個選項。
- `src/MiniExplorer/Strings/zh-Hant/Resources.resw`：新增 `Settings_AutoSyncTreeToFolder.Text` 與 `Settings_AutoRefreshDrives.Text`。
- `src/MiniExplorer/Views/MainWindow.SettingsDialog.cs`：抽出 `CreateToggleRow` 並於偏好設定對話框加入兩個獨立 `ToggleSwitch`。
- `src/MiniExplorer/Views/MainWindow.xaml.cs`：分別依 `AutoSyncTreeToFolder` 控制 `SyncTreeToActiveFolderAsync`、依 `AutoRefreshDrives` 控制 `_driveTimer`，並監聽 `ViewModel.Settings.PropertyChanged` 即時套用。
- `tests/MiniExplorer.Tests/Services/JsonSettingsServiceTests.cs`：補充兩個選項的預設值與序列化 round-trip 測試。
- `Directory.Build.props`：版本遞增至 `1.8.2`。

### 問題與解法
- 無。

## 2026-12-25 - v1.8.1

### 目標
簡化主工具列，將「偏好設定」移入更多 (`...`) 選單，並將更多按鈕移至工具列最右側。

### 變更
- `src/MiniExplorer/Views/MainWindow.xaml`：移除工具列獨立的「偏好設定」按鈕，在 `Toolbar_BookmarkFile` (`...`) 選單的「匯出書籤」下方加入分隔線與「偏好設定」項目，並將該按鈕移至工具列 `StackPanel` 最右端。
- `src/MiniExplorer/Strings/zh-Hant/Resources.resw`：將 `Toolbar_BookmarkFile.ToolTipService.ToolTip` 更新為「更多選項」，將 `Toolbar_Settings.ToolTipService.ToolTip` 改為 `Toolbar_SettingsMenu.Text`。
- `Directory.Build.props`：版本遞增至 `1.8.1`。

### 問題與解法
- 無。

### 驗證
- 已執行 `dotnet build` 確認編譯通過。

## 2026-12-25 - v1.8.0

### 目標
執行介面／功能優化清單 1～10 項、跨窗格拖曳頁籤、ZIP 進度與取消、工具列整理。

### 變更
- 新增 `Helpers/TypeAheadSearch.cs`、`Helpers/PathInput.cs`、`Services/UndoHistory.cs`、`Services/CutItemsTracker.cs`、`ViewModels/FileTaskViewModel.cs`、`Views/FileDragDrop.cs`，`ExplorerPaneControl` 拆出 Navigation／AddressBar／DragDrop。
- `Services/ShellFileOperationService.cs`：記錄可復原操作；ZIP 改為分段複製以回報進度並支援取消清理。
- `ViewModels/FolderTreeViewModel.cs`：自動展開遇到超過 500 個子資料夾即停止。

### 問題與解法
- `%TEMP%`（約 1.5 萬個子資料夾）使自動展開的側邊樹讓介面凍結 → 加上展開上限。
- 清單重設或移除列時焦點跳到另一窗格 → 先把焦點留在本窗格。
- 清單列把 `Enter` 標為已處理 → 以 `handledEventsToo` 接收。
- 資料夾列收不到拖放事件來源 → 改用指標座標找列。
- 位址建議清單只看得到路徑前段 → 改顯示資料夾名稱。

### 驗證
- `dotnet test` 全數通過；實機測過打字定位、剪下變淡、返回定位、`Enter`、位址列、就地命名、`Ctrl+Z`、ZIP 取消、跨窗格拖頁籤、拖到資料夾列／麵包屑、頁籤停留切換、三窗格篩選收合。

### 待辦／已知限制
- 拖到左側資料夾樹：模擬拖曳只收到 `DragEnter`，沒有 `DragOver`，功能無作用。
- 未實機驗證：滑鼠側鍵、磁碟插拔、拖到書籤、解壓縮進度、執行中關閉視窗。
- 復原紀錄只存在本次執行期間；合併資料夾的移動不可復原。

## 2026-12-25 - v1.7.0

### 目標
補上可能造成資料損失的漏洞，並改善檔案操作、排序、縮圖載入與問題追查能力。

### 變更
- `Services/ShellFileOperation.cs`（新增）、`Services/ShellFileOperationService.cs`：複製、移動、刪除、建立複本改用 `IFileOperation`，於專屬 STA 執行緒執行；回傳 `Models/FileOperationResult.cs`（要求數、完成數、永久刪除數、是否取消）。
- `ViewModels/MainViewModel.cs`：新增 `ShowOperationResult`，依實際結果顯示訊息；新文案放入 `Resources.resw`。
- `Helpers/DropOperationResolver.cs`（新增）、`Views/Controls/ExplorerPaneControl.xaml(.cs)`：拖放依磁碟與 `Ctrl`／`Shift` 決定複製或移動。
- `Helpers/SingleInstanceGuard.cs`（新增）、`App.xaml.cs`、`Views/MainWindow.xaml.cs`：單一實例，重複啟動時帶回原視窗。
- `Helpers/NaturalStringComparer.cs`（新增）：以 `StrCmpLogicalW` 排序檔案清單與左側目錄樹。
- `ViewModels/VisibleIconLoader.cs`（新增）、`ViewModels/ExplorerTabViewModel.cs`：由 `ContainerContentChanging` 驅動，只載入可見項目圖示；導覽歷史改於載入成功後才更新。
- `Services/FileLoggerProvider.cs`（新增）：背景執行緒寫入 `logs/app.log`，僅記錄 Warning 以上。
- 單元測試由 92 項增加至 116 項。
- `Directory.Build.props`：版本更新至 `1.7.0`。

### 問題與解法
- 刪除旗標同時使用 `FOF_NOCONFIRMATION` 與 `FOF_WANTNUKEWARNING` 時，網路路徑仍會無提示永久刪除 → 實測後移除 `FOF_NOCONFIRMATION`；本機檔案仍直接進回收筒，無回收筒的路徑會先詢問。
- 刪除／移動資料夾時 Shell 逐一處理子項目，單看回報碼會少算 → 改以來源是否已消失判斷完成數；複製時排除「等待處理」與「略過」回報碼。
- 於 `DragOver` 取得 deferral 後等待 `GetStorageItemsAsync` 會卡住整個拖放 → App 內拖曳直接使用起始時記下的路徑，外部拖入於背景讀取，讀到之前一律視為複製。
- 拖放完成時若回報 `Move`，來源程式可能自行刪除原檔 → 由本程式負責移動並回報 `Copy`。

### 待辦／已知限制
- 從其他程式拖入、跨磁碟拖放與 `Ctrl`／`Shift` 拖放僅以單元測試驗證判斷邏輯，尚未實機操作。
- ZIP 壓縮／解壓縮尚無進度與取消。
- 以系統管理員身分執行的實例無法與一般權限的實例互相通知，兩者仍可同時存在。
- 僅支援 Windows 11（x64／ARM64）。

---

## 2026-12-24 - v1.6.4

### 目標
支援點擊已選取檔案後再點擊一次（慢速雙擊）直接於介面上原地重新命名檔案／資料夾。

### 變更
- `Views/Controls/ExplorerPaneControl.xaml`：於清單與縮圖範本的檔名 `TextBlock` 標記 `Tag="ItemNameText"`，並於 `FileListArea` 新增原地重新命名覆蓋層（`InlineRenameCanvas` / `InlineRenameTextBox`）。
- `Views/Controls/ExplorerPaneControl.xaml.cs`：新增 `InlineRenameHandler`、以 `GetDoubleClickTime()` 控制延遲觸發的慢速雙擊偵測（避免與雙擊開啟、拖曳、框選衝突）、詳細資料／縮圖兩種檢視的覆蓋層定位、自動選取主檔名（保留副檔名）、`Enter`／`LostFocus` 送出、`Escape` 取消，以及捲動／切換選取／重新整理／切換檢視模式時自動收合。
- `Views/MainWindow.xaml.cs`：抽出共用的 `CommitRenameAsync` 並綁定至 `InlineRenameHandler`；於 `F2` 快捷鍵加入 `!isTextBox` 防護，避免原地編輯時誤開重新命名對話框。
- `Directory.Build.props`：版本更新至 `1.6.4`（`FileVersion` 為 `1.6.4.0`，`AssemblyVersion` 維持 `1.6.0.0`）。

### 問題與解法
- WinUI 3 `Tapped` 在 `SelectionChanged` 之後才觸發，若在 `Tapped` 內判斷是否已選取會誤判第一次點擊 → 改於 `PointerPressed`（`handledEventsToo: true`）記錄已為唯一選取項目的候選項目，於未拖曳的 `PointerReleased` 啟動延遲計時器，並在 `DoubleTapped`、`DragItemsStarting`、`SelectionChanged` 時取消。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。

---

## 2026-12-24 - v1.6.3

### 目標
取消書籤列的目前目錄高亮（移除底線與粗體樣式及相關狀態追蹤）。

### 變更
- `Views/MainWindow.xaml`：簡化書籤列項目範本，移除 `FontWeight` 粗體切換與底部強調色底線。
- `Models/BookmarkItem.cs`：移除 `IsCurrent` 屬性與不必要的 `ObservableObject` 繼承。
- `ViewModels/BookmarksBarViewModel.cs`：移除 `_lastCurrentPath`、`UpdateCurrentPath`、`ApplyCurrentPathHighlight` 與 `NormalizePathForComparison`。
- `ViewModels/MainViewModel.cs`：移除 `UpdateStatusFromActivePane` 對 `BookmarksBar.UpdateCurrentPath` 的呼叫。
- `tests/MiniExplorer.Tests/ViewModels/BookmarksBarViewModelTests.cs`：更新測試為僅驗證 `HasBookmarks` 動態更新。
- `Directory.Build.props`：版本更新至 `1.6.3`（`FileVersion` 為 `1.6.3.0`，`AssemblyVersion` 維持 `1.6.0.0`）。

### 問題與解法
- 無。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。

---

## 2026-12-24 - v1.6.2

### 目標
實作 7 項低改動、高效益優化：預覽窗格防抖與串流解碼解鎖檔案、縮圖快取鍵納入修改時間與並行載入、多窗格與多頁籤並行還原、`FileSystemWatcher` 錯誤自動補刷新、`ExplorerPaneControl` 非同步事件例外收斂，以及文字預覽讀取緩衝區重用。

### 變更
- `ViewModels/PreviewPaneViewModel.cs`：新增 `SelectionDebounceDelay`（預設 120ms），快速移動選取時避免連續觸發磁碟 I/O。
- `Views/Controls/PreviewPaneControl.xaml.cs`：圖片預覽改為背景讀取位元組後以 `MemoryStream` 搭配 `SetSourceAsync` 解碼並即時關閉檔案控制代碼（避免鎖住檔案與舊圖快取），加入取消控制並移除 UI 執行緒 `File.Exists` 與空 `catch`。
- `Services/ShellIconService.cs`：單檔圖示快取鍵加入 `item.DateModified.Ticks`，避免覆寫後顯示舊縮圖。
- `ViewModels/ExplorerTabViewModel.cs`：`LoadIconsSequentialAsync` 先套用已快取圖示，再以 `SemaphoreSlim(4)` 適度並行載入未快取圖示。
- `ViewModels/ExplorerPaneViewModel.cs`：`RestoreSessionAsync` 先建立所有頁籤並預填標題、選中目標頁籤，再優先載入作用中頁籤並並行載入其餘頁籤。
- `ViewModels/MainViewModel.cs`：`InitializeAsync` 將 `FolderTree` 與各窗格還原改為 `Task.WhenAll` 並行執行。
- `Services/FileSystemService.cs`：`DebouncedDirectoryWatcher.OnError` 觸發防抖計時器自動補做重新整理，防止緩衝溢位後清單失步。
- `Views/Controls/ExplorerPaneControl.xaml.cs`：新增 `RunSafeAsync` 並包覆所有裸露的 `async void` 事件處理器（頁籤、導覽、麵包屑、網址列與拖放）。
- `Services/FilePreviewService.cs`：`ReadTextSnippet` 改用 `ArrayPool<byte>.Shared` 租還緩衝區。
- `Directory.Build.props`：版本更新至 `1.6.2`（`FileVersion` 為 `1.6.2.0`，`AssemblyVersion` 維持 `1.6.0.0`）。

### 問題與解法
- `PreviewPaneControl` 改用 `SetSourceAsync` 時若快速切換圖片可能出現競態 → 以 `_imageLoadCts` 取消前一次尚未完成的解碼工作。
- `ExplorerPaneViewModel.RestoreSessionAsync` 建立頁籤時若未先設定 `Title` 會短暫顯示「新頁籤」→ 建立當下先以 `PathHelper.GetDisplayName` 填入資料夾名稱。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。

---

## 2026-12-24 - v1.6.1

### 目標
實作低改動、高效益的底層技術與架構優化：設定儲存防抖與快照隔離、JSON Source Generator、原地同步去字串配置、背景頁籤延遲監控整理、圖示快取拆分、預覽服務減少 I/O 與配置，並補齊事件解除訂閱。

### 變更
- `Services/AppJsonContext.cs`：新增 `JsonSerializerContext` Source Generator（`WriteIndented`、`CamelCase`、`UseStringEnumConverter`），涵蓋 `AppSettings` 與 `BookmarkExportDocument`。
- `Services/JsonSettingsService.cs`：改用 `AppJsonContext.Default` 取代反射序列化。
- `ViewModels/MainViewModel.cs`：
  - `SaveSettingsAsync()` 新增 200ms 防抖（`SaveSettingsDebounceDelay`），並改為建立獨立 `AppSettings` 快照避免背景序列化期間與 UI 修改產生競態；`SaveSettingsSync()` 會取消待寫入的防抖工作後立即同步儲存。
  - `Dispose()` 補上 `BookmarksBar.BookmarksChanged` 與 `Settings.SettingsChanged` 解除訂閱，並釋放 `_saveSettingsCts`。
- `ViewModels/ExplorerTabViewModel.cs`：
  - `SyncItemsInPlace` 改以 `ItemKey` 結構搭配 `ItemKeyComparer`（`OrdinalIgnoreCase`）消除 `ToUpperInvariant()` 暫存字串，並以字典加速存在性查詢。
  - `AttachWatcher` 於非作用中頁籤（`!IsSelected`）改標記 `_isDirty`，待切回該頁籤（`OnIsSelectedChanged`）時才補做靜默重新整理。
- `Services/ShellIconService.cs`：將共用圖示（`DIR:*`、`EXT:*`）獨立至 `ConcurrentDictionary`，僅讓單檔縮圖（`FILE:*`）走上限 512 筆的 `LruCache`，避免大圖庫擠出常用副檔名圖示；並移除 `StorageFolder`/`StorageFile` 前重複的 `Exists()` 檢查。
- `Services/FilePreviewService.cs`：改以單次 `FileInfo.Exists` 減少磁碟 stat；`DecodeWithSystemAnsiCodePage` 改用 `ArrayPool<byte>.Shared` 避免重複配置 `byte[]`。
- `Directory.Build.props`：版本更新至 `1.6.1`（`FileVersion` 為 `1.6.1.0`，`AssemblyVersion` 維持 `1.6.0.0`）。

### 問題與解法
- `SettingsChanged` 與 `BookmarksChanged` 原先使用匿名委派導致無法解除訂閱 → 抽出具名事件處理方法並在 `Dispose()` 對稱移除。
- `JsonSettingsService` 改用 Source Generator 後仍完整保留字串列舉與 camelCase 格式，且無須新增套件。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。
- 未來若有新增 UI 功能，建議延續 `partial class` 拆分策略瘦身 `ExplorerPaneControl.xaml.cs` 與 `MainWindow.xaml.cs`。

---

## 2026-12-24 - v1.6.0

### 目標
實作高 CP 值的介面與操作優化：篩選框清除與無結果提示、側邊欄一鍵摺疊、書籤列自動收合與目前目錄高亮、預覽窗格動態解碼與快捷按鈕、常用快捷鍵補齊、檢視模式圖示狀態同步，並收斂 `OnRootKeyDown` 例外處理。

### 變更
- `Models/AppSettings.cs`：新增 `IsSidebarVisible` 設定並記憶側邊欄顯示狀態。
- `Models/BookmarkItem.cs`：改繼承 `ObservableObject` 並新增 `[JsonIgnore] IsCurrent` 用於高亮目前目錄書籤。
- `ViewModels/BookmarksBarViewModel.cs`：新增 `HasBookmarks` 與 `UpdateCurrentPath()`，自動更新空狀態與目前目錄比對。
- `ViewModels/ExplorerTabViewModel.cs`：新增 `HasActiveFilter` 與 `EmptyStateText`，區分空資料夾與無符合篩選結果。
- `ViewModels/ExplorerPaneViewModel.cs`：新增 `SelectAdjacentTab(int delta)` 支援循環切換頁籤。
- `ViewModels/MainViewModel.cs`：新增 `IsSidebarVisible`、`ToggleSidebarAsync()`、`ViewModeIconGlyph`、`ViewModeToolTip`，並於狀態更新時同步書籤高亮。
- `Views/Controls/ExplorerPaneControl.xaml` / `.xaml.cs`：篩選框新增內嵌清除按鈕、`Esc` 清空並回到清單、`Enter` 聚焦清單，以及動態空狀態文案。
- `Views/Controls/PreviewPaneControl.xaml` / `.xaml.cs`：圖片預覽依窗格寬度與 DPI 動態調整 `DecodePixelWidth`（480～1600）；文字預覽新增自動換行切換與複製路徑按鈕。
- `Views/MainWindow.xaml` / `.xaml.cs`：
  - 工具列新增側邊欄摺疊按鈕（`Ctrl+B`）並讓檢視模式按鈕動態反映目前模式。
  - 書籤列無書籤時自動隱藏；符合目前目錄的書籤顯示底部強調色指示條。
  - `OnRootKeyDown` 補齊 `Alt+D`、`Backspace`、`Enter`、`Ctrl+Tab`／`Ctrl+Shift+Tab`、`Ctrl+Shift+N`、`Ctrl+H`、`Ctrl+B`，並以 `RunSafeAsync` 包覆所有非同步操作。
- `tests/MiniExplorer.Tests/ViewModels/BookmarksBarViewModelTests.cs`：補充 `HasBookmarks` 與 `UpdateCurrentPath` 測試。
- `Directory.Build.props`：版本更新至 `1.6.0`（`AssemblyVersion`／`FileVersion` 更新為 `1.6.0.0`）。

### 問題與解法
- 書籤高亮若新增 ValueConverter 會增加維護成本 → 直接以既有 `BoolToVisibilityConverter` 與 `BoolToFontWeightConverter` 搭配 `BookmarkItem.IsCurrent`（標記 `[JsonIgnore]` 避免污染 `settings.json`）完成。
- 預覽窗格拖曳調整寬度時若每次 `SizeChanged` 都重解碼圖片會造成抖動 → 加上 160 px 門檻且僅在需要更高解析度時重新解碼。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。
- 偏好設定對話框目前已獨立為 `MainWindow.SettingsDialog.cs`；未來可進一步轉為 XAML `ContentDialog`。
- `Ctrl+Z` 復原歷史與子目錄遞迴搜尋尚未實作，可視需求排入後續版本。

---

## 2026-12-24 - v1.5.0

### 目標
執行整體品質與架構優化：改善圖示快取與錯誤日誌輪替、強化預覽編碼偵測、採用系統真實檔案類型名稱、收斂 `async void` 例外風險、抽離對話框字串至資源檔、拆分大型 partial class，並補齊單元測試。

### 變更
- `Helpers/LruCache.cs`：新增執行緒安全的泛型 LRU 快取。
- `Services/ShellIconService.cs`：由原本滿 512 筆全清改用 `LruCache`，並加入 in-flight 請求去重，避免同時重複載入相同圖示。
- `App.xaml.cs`：`crash.log` 加入 1 MB 檔案大小輪替（保留一份 `.bak`）。
- `Services/FilePreviewService.cs`：純文字預覽支援 BOM 判斷、嚴格 UTF-8 驗證（含 64 KB 截斷邊界修剪）及系統 ANSI 字碼頁（如 Big5）回退解碼。
- `Services/FileSystemService.cs`：透過 `SHGetFileInfo` 快取取得 Windows 系統真實檔案類型名稱，失敗時回退為副檔名格式。
- `Strings/zh-Hant/Resources.resw`：補齊重新命名、刪除確認、壓縮 ZIP、新增檔案／資料夾、書籤匯入、系統選單設定等對話框文案。
- `Views/MainWindow.xaml.cs` / `Views/MainWindow.SettingsDialog.cs`：
  - 注入 `ILocalizationService` 並替換主要對話框與視窗標題之硬編碼字串。
  - 新增 `RunSafeAsync` 包覆原本未處理例外的 `async void` 事件處理器。
  - 將偏好設定與右鍵第一層系統選項設定對話框拆分至 `MainWindow.SettingsDialog.cs`（`MainWindow.xaml.cs` 由 2,268 行縮減至約 1,470 行）。
- `Views/Controls/ExplorerPaneControl.xaml.cs` / `Views/Controls/ExplorerPaneControl.ContextMenu.cs`：
  - 將右鍵選單建置與系統選項附加邏輯拆分至 `ExplorerPaneControl.ContextMenu.cs`。
- 單元測試：新增 `LruCacheTests`、`FilePreviewServiceTests`、`BookmarksBarViewModelTests`。
- `Directory.Build.props`：版本更新至 `1.5.0`（`AssemblyVersion`／`FileVersion` 更新為 `1.5.0.0`）。

### 問題與解法
- `ExplorerPaneControl.ContextMenu.cs` 拆分後缺少 `using Com.MiniExplorer.Services;` → 補上後可正常通過編譯。
- 不額外新增 `System.Text.Encoding.CodePages` NuGet 套件 → 改以 Windows 內建 `MultiByteToWideChar(CP_ACP, ...)` 處理非 UTF-8 編碼回退。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。
- 偏好設定對話框目前已獨立為 `MainWindow.SettingsDialog.cs`；未來可進一步轉為 XAML `ContentDialog`。
- `Ctrl+Z` 復原歷史與子目錄遞迴搜尋尚未實作，可視需求排入後續版本。

---

## 2026-12-24 - v1.4.15

### 目標
在查詢（篩選）結果中進入其他目錄後，自動移除查詢關鍵字，避免進入新目錄時項目被舊關鍵字隱藏。

### 變更
- `ViewModels/ExplorerTabViewModel.cs`：
  - 新增 `_suppressFilterApply` 旗標，切換至不同目錄時清空 `FilterText` 且不觸發額外一次 `ApplyFilterAndSort()` 與 `Items` 重設通知。
  - 重新整理或靜默更新同一目錄時保留目前查詢關鍵字。
- `tests/MiniExplorer.Tests/ViewModels/ExplorerTabViewModelTests.cs`：
  - 新增 `NavigateToAnotherDirectory_ClearsFilterTextAndShowsAllItems` 與 `RefreshSameDirectory_PreservesFilterText` 單元測試。
- `Directory.Build.props`：版本更新至 `1.4.15`。

### 問題與解法
- 直接於 `LoadDirectoryInternalAsync` 指派 `FilterText = string.Empty` 會經由 `OnFilterTextChanged` 額外觸發一次 `Items.ReplaceAll` → 以 `_suppressFilterApply` 抑制該次同步重繪，確保切換目錄仍只發出單次集合重設通知。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。

---

## 2026-12-23 - v1.4.14

### 目標
將偏好設定對話框的排版調整為更緊湊的高資訊密度配置，減少垂直高度與捲動需求。

### 變更
- `Views/MainWindow.xaml.cs`：
  - `顯示模式` 與 `主題色彩` 改為雙欄並排（`ColumnSpacing = 8`）。
  - `顯示字型大小` 區塊壓縮間距、重設按鈕與滑桿上下邊界。
  - `顯示隱藏檔案與資料夾` 改為單列左右配置（標籤在左、精簡 `ToggleSwitch` 在右）。
  - `清單顯示欄位` 改為單列左右配置（標籤在左、四個欄位核取方塊在右）。
  - `右鍵選單第一層系統選項` 改為單列左右配置（標題／摘要在左、「設定...」按鈕在右）。
  - 新增 `CreateSettingsDivider()` 以 `AppBorderBrush` 繪製細分隔線（取代先前不可見的空白 `Border`）。
  - `BuildAboutSection()` 縮小圖示（40→32）、標題字級與區塊間距，並合併精簡平台／授權／隱私說明。
  - 調整對話框 `MinWidth = 420`、`Spacing = 8`、`MaxHeight` 放寬為 `availableHeight - 160`。
- `Directory.Build.props`：版本更新至 `1.4.14`。

### 問題與解法
- 原先的分隔線 `Border` 未設定 `Background`，僅佔用垂直空白高度 → 改用 `AppBorderBrush` 繪製 1px 分隔線，視覺區隔更明確且佔用更小。

### 待辦／已知限制
- 僅支援 Windows 11（x64／ARM64）。

---

## 2026-12-19 - v1.4.13（雙架構發行）

### 目標
重新發行 v1.4.13 Release，同時提供 x64 與 ARM64 的非 Self-Contained 可攜 zip，不提供安裝檔。

### 變更
- `src/MiniExplorer/MiniExplorer.csproj`、`tests/MiniExplorer.Tests/MiniExplorer.Tests.csproj`：`Platforms` 新增 `ARM64`、`RuntimeIdentifiers` 新增 `win-arm64`，`PlatformTarget` 依 `Platform` 設定為 `x64` 或 `ARM64`。
- `MiniExplorer.sln`：新增 `Debug|ARM64` 與 `Release|ARM64` 組態。
- `Views/MainWindow.xaml.cs`：關於資訊的平台支援文字更新為「Windows 11 x64／ARM64」。
- 文件與版本說明：更新 `README.md`、`docs/BUILD.md`、`docs/USER_GUIDE.md`、`docs/DESIGN.md`、`docs/ARCHITECTURE.md`、`AGENTS.md`、`CHANGELOG.md`、`RELEASE_NOTES.md`，版本維持 `1.4.13`。
- 發行：以 `win-x64` 與 `win-arm64` 產出非 Self-Contained 可攜 zip，更新 GitHub Release `v1.4.13` 資產。

### 問題與解法
- 專案原本僅宣告 `x64` 平台與 `win-x64` RID → 擴充 `Platforms`／`RuntimeIdentifiers` 並移除寫死的 `PlatformTarget`，讓 ARM64 可透過 `-p:Platform=ARM64 -r win-arm64` 交叉發行。

### 待辦／已知限制
- ARM64 版本已成功發行，但尚未於 ARM64 實體裝置上手動操作驗證。
- 不提供安裝檔（MSIX／Installer），僅提供可攜 zip。

---

## 2026-12-19 - v1.4.13

### 目標
將目錄與檔案清單（詳細資料、縮圖檢視與左側資料夾樹）的排列調整得更緊密，提升同畫面顯示密度。

### 變更
- `ViewModels/DisplayTypographyViewModel.cs`：`RowHeight` 基準由 `28` 降為 `24`（下限 `20`），縮圖格尺寸由 `88×88` 調整為 `82×84`。
- `Styles/CommonStyles.xaml`：
  - `CompactRowHeight` 調整為 `24`。
  - `CompactListViewItemStyle` 的 `MinHeight` 降為 `20`、`Margin` 由 `0,1` 改為 `0`；`CompactTreeViewItemStyle` 的 `MinHeight` 降為 `20`。
  - `CompactGridViewItemStyle` 的 `Margin` 由 `2` 降為 `1`；`CompactColumnHeaderButtonStyle` 壓縮為 `MinHeight="22"`、`Padding="4,1"`。
- `Views/Controls/ExplorerPaneControl.xaml`：微調欄位標題列上下內距、名稱欄圖示間距與縮圖檢視格內距／間距。
- `Views/MainWindow.xaml`：微調資料夾樹圖示與名稱間距（`6` → `5`）。
- `tests/MiniExplorer.Tests/ViewModels/DisplayTypographyViewModelTests.cs`：同步更新預設列高與縮圖尺寸斷言。
- 版本更新至 `1.4.13`。

### 問題與解法
- 維持 `ListViewItem` 與 `DataTemplate` 左側各 `4 DIP`（合計 `8 DIP`）內距，確保與欄位標題列及框選右緣計算（`leftContentOffset = 8.0`）完全對齊。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-19 - v1.4.12

### 目標
提供按住滑鼠左鍵拖曳框選（滑過目錄或檔案時自動選取）功能，支援詳細資料與縮圖兩種檢視。

### 變更
- `Views/Controls/ExplorerPaneControl.xaml`：於檔案清單區域加入 `SelectionMarqueeCanvas` 與 `SelectionMarqueeBox`（跟隨主題 `AppAccentBrush`，不攔截滑鼠事件）。
- `Views/Controls/ExplorerPaneControl.xaml.cs`：
  - 新增空白處按住滑鼠左鍵拖曳框選（`OnFileListAreaPointerPressed`／`Moved`／`Released`／`CaptureLost`），同時保留既有項目 `CanDragItems="True"` 拖放功能。
  - 支援內容座標系命中測試與容器邊界快取、邊緣自動捲動（`DispatcherQueueTimer`）、`Ctrl` 切換選取與 `Shift` 累加選取。
  - 框選放開後抑制下一次 `Tapped` 以免誤清選取；切換檢視／重設資料／卸載時自動清理框選狀態。
  - 修正 `IsRightOfLastColumn` 只加總目前可見欄位寬度，確保隱藏欄位後右側空白處可正確觸發框選。
- 版本更新至 `1.4.12`。

### 問題與解法
- `ListView`／`GridView` 的 `CanDragItems="True"` 會在項目上啟動檔案拖放；框選限定於空白處與最後可見欄位右側起始，避免與檔案拖放衝突。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-19 - v1.4.11

### 目標
1. 多窗格模式下支援拖曳動態調整每個窗格大小並持久化比例。
2. 多窗格模式下在每個窗格右上角提供關閉（`×`）按鈕直接關閉該窗格。
3. 移除視窗窗格間可拖曳區域的垂直線。

### 變更
- `Views/Controls/ResizeGrip.cs`：新增 `ShowIndicatorLine` `DependencyProperty`（預設 `true`，維持欄位標題拖曳線顯示），設為 `false` 時隱藏垂直指示線但保留調整游標與拖曳功能。
- `Models/AppSettings.cs`：新增 `LeftPaneWeight`、`RightPaneWeight`、`ThirdPaneWeight`（預設 `1.0`）儲存各窗格比例。
- `ViewModels/ExplorerPaneViewModel.cs`：新增 `SwapStateWith` 供關閉左／中窗格時保留其餘窗格狀態與頁籤。
- `ViewModels/MainViewModel.cs`：
  - 新增 `LeftPaneWeight`／`RightPaneWeight`／`ThirdPaneWeight` 屬性與 `NormalizePaneWeight`。
  - 新增 `ClosePaneAsync` 處理 2／3 窗格下關閉任意窗格（同步移轉窗格內容、權重與焦點）。
- `Views/MainWindow.xaml` 與 `MainWindow.xaml.cs`：
  - 新增 `LeftPaneColumn`、`LeftRightResizeGripColumn`／`LeftRightResizeGrip`、`RightThirdResizeGripColumn`／`RightThirdResizeGrip` 並更新 `BannerContainer` `ColumnSpan` 為 5。
  - 所有窗格間 `ResizeGrip` 設為 `ShowIndicatorLine="False"`。
  - 實作相鄰窗格拖曳比例調整並於放開時存檔；綁定 `ClosePaneRequested`。
- `Views/Controls/ExplorerPaneControl.xaml` 與 `ExplorerPaneControl.xaml.cs`：
  - 於頁籤列右側（多窗格模式才顯示）新增 `ClosePaneButton`（`×`）與 `ClosePaneRequested` 事件。
- `Strings/zh-Hant/Resources.resw`：新增 `Pane_Close.ToolTipService.ToolTip`。
- 版本更新至 `1.4.11`。

### 問題與解法
- 無。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-19 - v1.4.10

### 目標
1. 支援自訂目錄／檔案清單要顯示或隱藏的欄位（名稱固定顯示）。
2. 將 AP 圖示改為橘色主色並簡化造型。

### 變更
- `Models/ColumnWidthsSettings.cs`：新增 `HiddenColumns`（`List<FileSortColumn>`），預設為空集合。
- `ViewModels/ColumnLayoutViewModel.cs`：新增 `HiddenColumns`、`IsNameVisible`／`IsDateModifiedVisible`／`IsTypeVisible`／`IsSizeVisible`、`ColumnVisibilityChanged`、`NormalizeHiddenColumns`、`IsColumnVisible`、`SetColumnVisible`、`ShowAllColumns`，並於 `LoadFrom`／`Export` 持久化（忽略 `Name`）。
- `Views/Controls/ExplorerPaneControl.xaml` 與 `ExplorerPaneControl.xaml.cs`：
  - 欄位標題與清單列儲存格綁定 `SharedColumnLayout` 的可見性屬性。
  - 新增欄位標題列右鍵選單（`OnDetailsHeaderRightTapped`），可切換顯示／隱藏欄位與一鍵顯示所有欄位，並自動儲存。
  - 更新 `UpdateColumnDropIndicator`，拖曳重排欄位時跳過已隱藏欄位。
- `Views/MainWindow.xaml.cs`：偏好設定對話框新增「清單顯示欄位」勾選區（名稱固定勾選且停用），關閉時若有變更自動存檔。
- `Strings/zh-Hant/Resources.resw`：新增 `Settings_Columns.Text`。
- `Assets/AppIcon.png` 與 `Assets/AppIcon.ico`：重繪為簡化版暖橘色資料夾圖示（無縫圓角頁籤、單一白色圓角條），保留完整多尺寸（16～256 px）。
- `tests/MiniExplorer.Tests/ViewModels/ColumnLayoutViewModelTests.cs`：新增欄位顯示／隱藏、`Name` 鎖定、`LoadFrom`／`Export` 與 `ShowAllColumns` 測試。
- 版本更新至 `1.4.10`。

### 問題與解法
- 初版圖示左側頁籤與本體交界有細微缺口 → 補齊左側垂直填色並重新以 1024 px 4x 超採樣輸出多尺寸圖示。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-19 - v1.4.9

### 目標
修復拖曳欄位標題時，欄位沒有變動的問題。

### 變更
- `Views/Controls/ExplorerPaneControl.xaml.cs`：
  - 在 `OnHeaderPointerCaptureLost` 過濾非 `HeaderColumnsPanel` 的 `OriginalSource`，避免子 `Button` 釋放指標擷取時冒泡取消拖曳。
  - 進入拖曳門檻時先釋放 `_pendingDragSourceButton` 的指標擷取，再由 `HeaderColumnsPanel` 擷取指標並追蹤 `_hasHeaderPointerCapture`。
- 版本更新至 `1.4.9`。

### 問題與解法
- 原因：在 `HeaderColumnsPanel` 以 `handledEventsToo: true` 監聽 `PointerCaptureLost`，進入拖曳門檻呼叫 `HeaderColumnsPanel.CapturePointer` 接手子 `Button` 的擷取時，子 `Button` 的 `PointerCaptureLost` 立即冒泡上來，觸發 `EndColumnDrag` 當場取消拖曳。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-19 - v1.4.8

### 目標
支援拖曳詳細資料檢視的欄位標題來調整欄位順序，並同步所有窗格與持久化儲存至設定檔。

### 變更
- `Models/ColumnWidthsSettings.cs`：新增 `ColumnOrder`（`List<FileSortColumn>`），預設為 `Name`、`DateModified`、`Type`、`Size`。
- `ViewModels/ColumnLayoutViewModel.cs`：新增 `ColumnOrder`、`ColumnOrderChanged` 事件、`NormalizeColumnOrder`、`GetColumnWidth`、`MoveColumn`，並於 `LoadFrom`／`Export` 載入與匯出欄位順序。
- `Views/Controls/ExplorerPaneControl.xaml` 與 `ExplorerPaneControl.xaml.cs`：
  - 為欄位標題與清單列儲存格加上 `Tag`，並新增 `ColumnDropIndicator` 拖曳插入指示線。
  - 以指標事件（6 DIP 拖曳門檻）實作欄位標題拖曳排序，避開 `ResizeGrip` 並於拖曳完成時抑制單擊排序。
  - 透過 `ContainerContentChanging` 與 `ColumnOrderChanged` 同步所有已實現列與標題順序。
  - 欄位順序異動時觸發 `ColumnWidthsChanged` 沿用既有自動存檔流程。
- `tests/MiniExplorer.Tests/ViewModels/ColumnLayoutViewModelTests.cs` 與 `Services/JsonSettingsServiceTests.cs`：新增欄位移動、正規化與 JSON 來回序列化測試。
- 版本更新至 `1.4.8`。

### 問題與解法
- WinUI 3 `Button` 內部處理指標按下事件會攔截一般 `PointerPressed` → 在 `HeaderColumnsPanel` 以 `handledEventsToo: true` 註冊指標事件，並以 6 DIP 橫向門檻區分點擊排序與拖曳換序。
- 避免重置 `ItemsSource` 造成閃爍 → 在 `ContainerContentChanging` 與 `ColumnOrderChanged` 原地重排 `StackPanel.Children`。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 拖曳欄位視覺回饋與雙／三窗格同步仍需在 Windows 11 桌面實測確認。

---

## 2026-12-19 - v1.4.7

### 目標
改善四項介面操作細節：雙擊頁籤跳至上一層目錄、路徑麵包屑顯示手指游標、目錄／檔案清單右側空白處不顯示 hover 效果、欄位標題分隔線常駐顯示。

### 變更
- 雙擊頁籤：`Views/Controls/ExplorerPaneControl.xaml` 與 `ExplorerPaneControl.xaml.cs` 在 `TabViewItem` 綁定 `DoubleTapped="OnTabItemDoubleTapped"`，排除關閉按鈕（`ButtonBase`）後於 `CanGoUp` 為真時呼叫 `GoUpAsync()`。
- 路徑手指游標：新增 `Views/Controls/HandCursorGrid.cs`（設定 `ProtectedCursor = Hand` 與透明底色），並於 `ExplorerPaneControl.xaml` 的 `BreadcrumbBar.ItemTemplate` 包裹路徑文字。
- 空白處不顯示 hover：`Styles/CommonStyles.xaml` 的 `CompactListViewItemStyle` 將 `HorizontalAlignment` 與 `HorizontalContentAlignment` 設為 `Left`，讓 `ListViewItem` 寬度貼合四個欄位而非延伸至右側空白區。
- 欄位分隔線常駐：`Views/Controls/ResizeGrip.cs` 將指示線預設設為 `Width = 1`、`Opacity = 1.0`（滑過與拖曳時加寬至 `2`，拖曳時改用 `AppAccentBrush`），並補齊 `ThemeDictionaries` 筆刷解析及 `Loaded`／`ActualThemeChanged` 更新。
- 版本更新至 `1.4.7`。

### 問題與解法
- `ProtectedCursor` 為 `protected` 屬性，無法直接在 XAML 指定 → 新增極簡 `HandCursorBorder` 控制項重用與 `ResizeGrip` 相同的 WinUI 3 官方模式。
- `DetailsListView` 的 `ListViewItem` 預設橫向填滿整個窗格，導致滑過最後一欄右側空白處也會觸發 hover 高亮 → 將 `HorizontalAlignment`／`HorizontalContentAlignment` 改為 `Left`，讓項目寬度僅涵蓋欄位範圍。
- `ResizeGrip` 原本僅在滑過時將 `Opacity` 設為 `0.85`，且只查 `Application.Current.Resources` 未查 `ThemeDictionaries` → 改為常駐顯示並依 `ActualTheme` 解析目前主題的 `AppBorderBrush`／`AppAccentBrush`。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 四項 UI 行為仍需在 Windows 11 桌面實測確認（含深淺色與主題切換下的分隔線顯示）。

---

## 2026-12-19 - v1.4.6

### 目標
修正啟用「顯示隱藏檔」後工具列切換按鈕勾選背景過深、圖示對比不足的問題，以及偏好設定視窗捲動時浮動卷軸覆蓋介面文字的問題。

### 變更
- 切換按鈕：`Styles/CommonStyles.xaml` 的 `CompactToggleButtonStyle` 改為自訂 `ControlTemplate` 與 `VisualState`，勾選狀態改用 `AppActiveTabBackgroundBrush` 底色與 `AppActiveTabBorderBrush` 邊框，滑過與按下狀態沿用主題 `AppHoverBrush`／`AppListSelected*Brush`；同時套用於「顯示隱藏檔」與「預覽窗格」切換按鈕。
- 偏好設定：`Views/MainWindow.xaml.cs` 的偏好設定內容面板右側預留 20 DIP，系統右鍵選項設定清單面板右側預留 16 DIP，避免浮動卷軸重疊按鈕與文字。
- 版本與文件：版本更新至 `1.4.6`，更新 `CHANGELOG.md` 與 `RELEASE_NOTES.md`。

### 問題與解法
- `ToggleButton` 勾選狀態使用預設深色強調背景，與深色 `AppTextPrimaryBrush` 圖示對比不足 → 以主題既有的使用中頁籤底色與邊框筆刷自訂勾選外觀，維持 10 款主題與淺色／深色模式的一致可讀性。
- WinUI `ScrollViewer` 浮動卷軸覆蓋內容右緣 → 在捲動內容面板預留右側空間，不必加大對話框寬度即可避免重疊。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 各主題勾選按鈕對比與偏好設定卷軸間距仍需在 Windows 11 桌面實測確認。

---

## 2026-12-19 - v1.4.5

### 目標
將設定入口統一更名為「偏好設定」，把「關於」整合進偏好設定並移除工具列第一層關於按鈕，同時放大工具列圖示並重繪隱藏檔、匯入書籤與匯出書籤圖示。

### 變更
- 工具列：`Views/MainWindow.xaml` 移除「關於」按鈕，設定按鈕的無障礙名稱改為「偏好設定」；主工具列 `FontIcon` 由 14 DIP 放大為 16 DIP。
- 圖示重繪：`Views/MainWindow.xaml` 以 24×24 向量 `Path` 幾何重繪「顯示隱藏檔」（眼睛加斜線）、「匯入書籤」（箭頭指向右側書籤）與「匯出書籤」（箭頭由左側書籤向右離開），顯示尺寸 16 DIP 並跟隨主題筆刷。
- 偏好設定：`Views/MainWindow.xaml.cs` 移除 `OnAboutClick` 與獨立關於對話框，新增 `BuildAboutSection()` 並併入偏好設定底部；對話框標題改為「偏好設定」，內容包在限高 `ScrollViewer` 避免小視窗溢出。
- 資源與文件：`Strings/zh-Hant/Resources.resw` 更新工具提示與 `Settings_Title`、移除 `Toolbar_About`；更新 `CHANGELOG.md`、`RELEASE_NOTES.md`、`README.md`、`docs/DESIGN.md`、`docs/USER_GUIDE.md` 與版本至 `1.4.5`。

### 問題與解法
- 偏好設定加入完整關於區塊後高度增加，可能在較矮視窗超出 `ContentDialog` → 以 `ScrollViewer` 依主視窗高度限制最大高度並啟用垂直捲動。
- 三個重繪圖示需在深淺色與十款主題下維持一致色彩 → 使用 `Path` 搭配 `ThemeResource AppTextPrimaryBrush`，不寫死顏色。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- 工具列圖示放大與三個重繪圖示的實際視覺效果仍需在 Windows 11 桌面確認。

---

## 2026-12-19 - v1.4.4

### 目標
將雙窗格改為 1～3 窗格循環、加入 `Ctrl + 滑鼠滾輪` 字級縮放，並重排工具列（展開「更多選項」、移除「右鍵選單系統選項設定」入口、把右側按鈕移到左側）。

### 變更
- 工具列：`Views/MainWindow.xaml`／`Views/MainWindow.xaml.cs` 移除「更多選項」`MenuFlyout` 與「右鍵選單系統選項設定」項目（功能保留於「設定與外觀」），將匯入書籤、匯出書籤、關於、預覽窗格、設定改為靠左的直接按鈕；更新 `Strings/zh-Hant/Resources.resw`。
- 字級縮放：`MainWindow` 於 `RootGrid` 以 `handledEventsToo: true` 註冊 `PointerWheelChanged`，按住 `Ctrl` 時依滾輪方向呼叫既有 `StepDisplayFontSize`；更新設定對話框快捷鍵提示。
- 窗格循環：新增 `Models/PaneLayout.cs` 集中處理 1～3 正規化、`1→2→3→1` 循環與「另一窗格」目標；`AppSettings` 新增 `PaneCount`、`ThirdPaneTabs`、`ThirdActiveTabIndex` 並保留 `IsDualPaneEnabled` 相容遷移。
- `ViewModels/MainViewModel.cs` 新增 `ThirdPane`、`CyclePaneCountAsync`、`GetOtherPane`、三窗格工作階段還原與儲存；`Views/MainWindow.xaml` 新增第三窗格與欄位；`ExplorerPaneControl` 的 `IsDualPaneActive` 更名為 `IsMultiPaneActive`。
- 測試與文件：新增 `PaneLayoutTests`、擴充 `JsonSettingsServiceTests`；更新 `CHANGELOG.md`、`RELEASE_NOTES.md`、`README.md`、`docs/USER_GUIDE.md`、`docs/ARCHITECTURE.md`、`docs/DESIGN.md` 與版本至 `1.4.4`。

### 問題與解法
- 舊設定檔只有 `isDualPaneEnabled`，無法區分「未設定」與「1 窗格」→ `PaneCount` 預設 `0` 作為未設定哨兵，載入時由 `PaneLayout.Normalize` 對舊布林值遷移為 2 或 1 窗格，儲存時同步寫出舊欄位。
- 三窗格下原本 `InactivePane` 只回傳左右窗格之一，會讓第三窗格操作目標錯誤 → 改由 `GetOtherPane` 依可視窗格順序循環選取下一個窗格。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。
- Ctrl + 滑鼠滾輪與三窗格實際互動仍需在 Windows 11 桌面手動操作確認。

---

## 2026-12-09 - v1.4.3

### 目標
針對 `crash.log` 確認的原生 WinUI 3 `XamlUnhandledException`（`0x80070057` / `E_INVALIDARG`，無 C# 堆疊），避免 `ListView`／`GridView` 在集合經由 `SyncItemsInPlace` 異動後再接收 `NotifyCollectionChangedAction.Reset` 而當機，並加入近期操作軌跡診斷紀錄。

### 變更
- `ViewModels/ExplorerTabViewModel.cs` 與 `Views/Controls/ExplorerPaneControl.xaml.cs`：新增 `ItemsResetting`／`ItemsResetCompleted` 事件，於執行 `Items.ReplaceAll`（切換目錄、排序、篩選）前先將 `DetailsListView.ItemsSource` 與 `ThumbnailsGridView.ItemsSource` 解除繫結（設為 `null`），待集合替換完成後再重新繫結，完全避開 WinUI 3 `ModernCollectionBasePanel` 處理 `Insert` 後緊接 `Reset` 時的原生 `E_INVALIDARG` 當機。
- `Helpers/DiagnosticTrace.cs` 與 `App.xaml.cs`：新增輕量級記憶體內環形軌跡記錄器（保留最近 40 筆導覽／右鍵命令／清單異動事件），於未處理例外寫入 `%AppData%\MiniExplorer\crash.log` 時一併附帶版本號（`AssemblyFileVersion`）與近期軌跡。
- 版本與文件：更新 `Directory.Build.props`（`1.4.3`）、`CHANGELOG.md` 與 `RELEASE_NOTES.md`。

### 問題與解法
- 由 `%AppData%\MiniExplorer\crash.log` 確認 v1.4.2 仍出現純原生 XAML `System.ArgumentException`（`0x80070057`，無 C# 堆疊），代表非 C# 邏輯拋出而是 WinUI 3 清單面板在處理 `Reset` 時發生內部狀態衝突 → 改為在 `ReplaceAll` 前後先解除再重掛 `ItemsSource`，讓清單面板乾淨重建。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-09 - v1.4.2

### 目標
將清單滑鼠移過（PointerOver）的高亮底色調淺，並進一步修正 7-Zip 解壓縮後雙擊進入目錄時發生 WinUI 3 `Microsoft.UI.Xaml.dll` 當機（`0x80070057` / `0x8000ffff`）的問題。

### 變更
- 調淺清單滑鼠移過效果顏色：
  - 更新 `Styles/Themes/` 全部 10 款主題（淺色與深色模式）的 `ListViewItemBackgroundPointerOver` 與 `GridViewItemBackgroundPointerOver`，將原色彩往 `AppSurfaceBrush` 淡化約 55%，使滑鼠滑過目錄與檔案時的動態底色更柔和不搶眼。
- 修復雙擊進入剛解壓縮目錄時的 WinUI 3 當機與補齊診斷紀錄：
  - `Views/Controls/ExplorerPaneControl.xaml.cs`：`OnFileDoubleTapped` 改以 `DispatcherQueue.TryEnqueue` 延後至雙擊手勢路由結束後再清空選取並觸發導覽，避免熱快取目錄在極短時間內完成載入並透過 `NotifyCollectionChangedAction.Reset` 拆解正在處理手勢的 `ListViewItem` 容器而觸發 `E_INVALIDARG`／`E_UNEXPECTED`。
  - `Views/Controls/ExplorerPaneControl.xaml` 與 `ExplorerPaneControl.xaml.cs`：`DetailsListView` 與 `ThumbnailsGridView` 改由 `UpdateViewModeVisibility` 僅將 `ItemsSource` 繫結於目前顯示中的檢視元件，避免隱藏的 `GridView` 同時接收集合變更通知。
  - `ViewModels/ExplorerTabViewModel.cs`：`UpdateBreadcrumbs` 改採共同前綴增量更新（保留相同前段、僅移除尾端多餘區段並附加新區段），避免 `BreadcrumbBar` 每次進入子目錄都經歷整批 `Clear()` + 重建。
  - `App.xaml.cs`：於 `UnhandledException` 與 `AppDomain.CurrentDomain.UnhandledException` 補上寫入 `%AppData%\MiniExplorer\crash.log` 的致命錯誤紀錄（不輸出主控台），方便日後若仍有異常可直接定位精確堆疊。
- 版本與文件：更新 `Directory.Build.props`（`1.4.2`）、`CHANGELOG.md` 與 `RELEASE_NOTES.md`。

### 問題與解法
- v1.4.1 實測於 7-Zip 解壓縮後進入目錄仍於 `Microsoft.UI.Xaml.dll` 發生 `0xc000027b`（`0x80070057` 與 `0x8000ffff`）→ 排除同步雙擊手勢期間拆解容器、隱藏 `GridView` 同步更新與 `BreadcrumbBar` 整批清除重繪等 WinUI 3 常見觸發點，並加入 `crash.log` 診斷記錄。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-09 - v1.4.1

### 目標
移除清單焦點與選取項目的框線（僅保留底色）、修復操作 7-Zip 解壓縮後進入解壓縮目錄導致應用程式當掉的問題，並更換右鍵選單第一層系統選項圖示。

### 變更
- 清單焦點／選取項目去框線：
  - `Styles/CommonStyles.xaml`：`CompactListViewItemStyle` 與 `CompactGridViewItemStyle` 改為 `BorderThickness="0"`、`UseSystemFocusVisuals="False"`、`FocusVisualPrimaryThickness="0"`、`FocusVisualSecondaryThickness="0"`，僅保留主題選取底色。
  - `Views/Controls/ExplorerPaneControl.xaml` 與 `ExplorerPaneControl.xaml.cs`：移除選取與容器更新時動態套用的外框筆刷邏輯（`ContainerContentChanging`、`UpdateSelectionContainerBorders`、`ApplyItemContainerSelectionBorder`）。
- 修復 7-Zip 解壓縮後進入目錄當機（`Microsoft.UI.Xaml.dll` `0xc000027b` / `E_INVALIDARG` `0x80070057` 與 `combase.dll` `RO_E_CLOSED` `0x80000019`）：
  - `ViewModels/ExplorerTabViewModel.cs`：`SyncItemsInPlace` 改以 `RemoveAt` + `Insert` 取代 `Items.Move`（避免 WinUI 3 `ListView`／`GridView` 處理 `NotifyCollectionChangedAction.Move` 觸發 `E_INVALIDARG`），並修正比對鍵避免重複項；同時改善 `_loadCts`／`_iconCts` 的取消與釋放時機，避免執行中的非同步 WinRT 縮圖載入存取已釋放的 `CancellationTokenSource`。
  - `Services/ShellContextMenuService.cs`：`ShellContextMenuSession` 加入 `_isInvoking`／`_disposePending` 重入保護（防止殼層延伸功能在 `InvokeCommand` 期間泵送訊息時被延遲的 `Dispose` 提前釋放），並於 UI STA 執行緒確實透過 `Marshal.FinalReleaseComObject` 釋放 `IShellFolder`／`IContextMenu` RCW，避免交由 MTA Finalizer 執行緒釋放 7-Zip COM 物件。
  - `Views/Controls/ExplorerPaneControl.xaml.cs`、`Views/MainWindow.xaml.cs` 與 `Views/Controls/PreviewPaneControl.xaml.cs`：進入目錄前先清空清單選取狀態並補齊雙擊與圖片預覽的例外防護。
- 右鍵選單第一層系統選項圖示：
  - `Views/Controls/ExplorerPaneControl.xaml.cs`：移除原本與「顯示更多系統選項」重複的 `\uE712`（`...`）圖示，改由 `ResolveShellMenuIconGlyph` 依項目語意自動套用 Fluent 圖示（壓縮工具 `\uF012`、編輯器 `\uE943`、終端機 `\uE756`、傳送到／共用 `\uE72D`、安全性掃描 `\uE7EF`，預設子選單 `\uEA86`、預設動作 `\uE8A7`）。
- 版本與文件：更新 `Directory.Build.props`（`1.4.1`）、`CHANGELOG.md` 與 `RELEASE_NOTES.md`。

### 問題與解法
- 檢視 Windows 應用程式事件紀錄確認 4 次當機皆為 `Microsoft.UI.Xaml.dll` `0xc000027b`，內層錯誤碼分別為 `0x80070057`（`E_INVALIDARG`）與 `0x80000019`（`RO_E_CLOSED`）→ 針對 `SyncItemsInPlace` 的 `ObservableCollection.Move`、`CancellationTokenSource` 提前釋放、以及 `ShellContextMenuSession` COM 生命週期進行一併修正。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-09 - v1.4.0

### 目標
強化使用中頁籤與清單焦點／選取項目的視覺辨識度，並新增目錄與檔案右鍵選單第一層可自訂顯示 Windows 系統選項的功能。

### 變更
- 使用中頁籤視覺強化：
  - 更新 `Styles/Themes/` 全部 10 款主題（淺色與深色模式）新增 `AppActiveTabBackgroundBrush`、`AppActiveTabBorderBrush` 及 WinUI `TabView` 專屬主題資源（`TabViewBackground`、`TabViewItemHeaderBackgroundSelected`、`TabViewItemHeaderForegroundSelected`、`TabViewItemHeaderForeground` 等）。
  - `ViewModels/ExplorerTabViewModel.cs` 與 `ViewModels/ExplorerPaneViewModel.cs` 新增並同步 `IsSelected` 狀態；新增 `Helpers/BoolToFontWeightConverter.cs` 並於 `App.xaml` 註冊；`Views/Controls/ExplorerPaneControl.xaml` 為使用中頁籤加入底部 3 DIP 強調色指示條與粗體標題。
- 清單焦點／選取項目視覺強化：
  - 全部 10 款主題新增高對比選取背景與外框筆刷（`AppListSelectedBackgroundBrush`、`AppListSelectedPointerOverBrush`、`AppListSelectedBorderBrush`）並覆寫 `ListViewItem`／`GridViewItem` 選取背景與左側指示條資源。
  - `Styles/CommonStyles.xaml` 強化 `CompactListViewItemStyle` 並新增 `CompactGridViewItemStyle`（2 DIP 強調色鍵盤焦點外框與圓角）；`Views/Controls/ExplorerPaneControl.xaml` 與 `ExplorerPaneControl.xaml.cs` 於選取與容器更新時同步套用強調色外框。
- 目錄／檔案右鍵選單第一層系統選項設定：
  - 新增 `Models/SystemContextMenuSettings.cs`、`Models/ShellMenuItemInfo.cs`、`Helpers/ShellContextMenuMatcher.cs` 與 `Services/IShellContextMenuSession.cs`；擴充 `Models/AppSettings.cs`、`ViewModels/SettingsViewModel.cs` 與 `ViewModels/MainViewModel.cs` 保存設定至 `settings.json`。
  - 擴充 `Services/IShellContextMenuService.cs` 與 `Services/ShellContextMenuService.cs`：實作 `OpenContextMenuSession` 與 `QueryAvailableMenuItems`，支援透過 `IContextMenu`／`IContextMenu2`／`IContextMenu3` 枚舉頂層與子選單項目（含 `WM_INITMENUPOPUP` 延遲載入子選單如 7-Zip、傳送到）並於點擊時直接執行。
  - `Views/MainWindow.xaml`、`Views/MainWindow.xaml.cs` 與 `Strings/zh-Hant/Resources.resw` 於「設定與外觀」及工具列「更多選項」新增「右鍵選單第一層系統選項設定」對話框，支援分別設定目錄與檔案、自動掃描本機已安裝系統選項、從範例檔案掃描以及自訂關鍵字新增。
  - `Views/Controls/ExplorerPaneControl.xaml.cs` 依設定動態將符合的 Windows 系統選項（含子選單）直接注入第一層右鍵選單，並於選單關閉後以低優先序安全釋放 COM 工作階段。
- 測試與文件：新增 `tests/MiniExplorer.Tests/Helpers/ShellContextMenuMatcherTests.cs`，擴充 `JsonSettingsServiceTests` 與 `ExplorerPaneViewModelTests`；更新 `Directory.Build.props`（`1.4.0`）、`CHANGELOG.md` 與 `RELEASE_NOTES.md`。

### 問題與解法
- WinUI 3 `MenuFlyout.Closed` 可能早於 `MenuFlyoutItem.Click` 觸發，若在 `Closed` 同步釋放 `IShellContextMenuSession` 會導致系統命令無法執行 → 於 `Closed` 改以 `DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, session.Dispose)` 延後釋放，確保點擊執行完成後仍能確實回收所有 COM 與 HMENU 資源。
- 無法在已開啟的「設定與外觀」`ContentDialog` 內再開啟第二個 `ContentDialog` → 點擊設定按鈕時先關閉設定對話框並於 `ShowAsync()` 結束後開啟系統選項設定對話框，避免 WinUI 單一對話框限制例外。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-09 - v1.3.1

### 目標
移除排序欄位標題下方的橫條標示，並將應用程式圖示改為簡潔易辨識的幾何資料夾雙窗格圖案。

### 變更
- 排序欄位標示：`Views/Controls/ExplorerPaneControl.xaml` 與 `Views/Controls/ExplorerPaneControl.xaml.cs` 移除 `NameSortIndicatorBar`、`DateSortIndicatorBar`、`TypeSortIndicatorBar`、`SizeSortIndicatorBar` 四個底部橫條元件與相關顯示邏輯，改以粗體強調色標題與升降冪箭頭呈現目前排序狀態。
- App 圖示：`Assets/AppIcon.png`（`256×256`）與 `Assets/AppIcon.ico`（包含 `16`、`24`、`32`、`48`、`64`、`256` 多解析度 PNG 封裝圖示）更新為簡潔 Fluent 藍色圓角資料夾搭配雙窗格白底標誌，提升小尺寸工作列與標題列的辨識度。
- 版本與文件：更新 `Directory.Build.props`（`1.3.1`）、`CHANGELOG.md` 與 `RELEASE_NOTES.md`。

### 問題與解法
- 初版圖示前蓋外框描邊在 256×256 底部圓角處產生些微亮邊 → 改用 `SetClip` 僅於前蓋頂部內部繪製柔和反光線，確保圖示外緣乾淨俐落。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

---

## 2026-12-08 - v1.3.0

### 目標
新增「顯示字型大小」設定，讓使用者可自由調整並即時套用全應用程式字型大小與對應列高。

### 變更
- 設定與排版模型：`Models/AppSettings.cs` 新增 `DisplayFontSize`（預設 `13`）；新增 `ViewModels/DisplayTypographyViewModel.cs` 集中管理正文字級（`10`～`22 pt`）與連動的次要字級、標題字級、縮圖字級、清單／樹狀列高、輸入框高度、清單圖示尺寸與縮圖格尺寸，並於 `App.xaml.cs` 註冊為全域資源 `SharedTypography`。
- ViewModel 串接：更新 `ViewModels/SettingsViewModel.cs` 與 `ViewModels/MainViewModel.cs`，載入／儲存 `DisplayFontSize` 並提供 `StepDisplayFontSize` 與 `ResetDisplayFontSize`。
- XAML 即時繫結：更新 `Styles/CommonStyles.xaml`、`Views/MainWindow.xaml`、`Views/Controls/ExplorerPaneControl.xaml`、`Views/Controls/PreviewPaneControl.xaml`，將書籤列、左側資料夾樹、分頁列、麵包屑與路徑／篩選列、欄位標題、詳細資料與縮圖清單、預覽窗格及狀態列全面繫結至 `SharedTypography`，調整時立即無閃爍生效且不截斷文字。
- 設定介面與快捷鍵：`Views/MainWindow.xaml.cs` 於「設定與外觀」對話框新增「顯示字型大小」滑桿（含即時預覽與重設按鈕），並新增主視窗快捷鍵 `Ctrl + +`、`Ctrl + -`、`Ctrl + 0`；同步更新 `Strings/zh-Hant/Resources.resw`。
- 測試與文件：新增 `tests/MiniExplorer.Tests/ViewModels/DisplayTypographyViewModelTests.cs` 並擴充 `JsonSettingsServiceTests`（共 37 項單元測試全數通過）；更新 `Directory.Build.props`（`1.3.0`）、`CHANGELOG.md` 與 `RELEASE_NOTES.md`。

### 問題與解法
- WinUI 3 的 `StaticResource` 與 `Style` `Setter` 無法在執行期動態響應一般數值資源變更，且 `CompactListViewItemStyle` 原有固定 `MinHeight="28"` 會阻礙小字級縮減列高 → 改採與 `SharedColumnLayout` 一致的 `SharedTypography`（`ObservableObject`）資源繫結，並將容器樣式 `MinHeight` 下限調整為 `24`，確保放大與縮小皆即時流暢套用。

### 待辦／已知限制
- 僅支援 Windows 11 x64（不支援 ARM64）。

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
