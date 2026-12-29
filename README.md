# mini檔案總管（MiniExplorer）

一款為 Windows 11 打造的輕量級、高資訊密度多頁籤檔案總管，靈感來自
[Explorer++](https://explorerplusplus.com/)，以 **.NET 10** 與 **WinUI 3** 開發。
介面採緊湊的 4 DIP 格線設計，讓單一畫面能同時瀏覽更多檔案與資訊，適合需要高效率
本機檔案操作的進階使用者。

> 本專案以 MIT License 釋出，完全於本機運作，不收集、也不傳送任何個人資料。

## 目錄

- [主要功能](#主要功能)
- [系統需求](#系統需求)
- [下載與執行](#下載與執行)
- [建置與測試](#建置與測試)
- [專案結構](#專案結構)
- [文件](#文件)
- [授權與隱私](#授權與隱私)

## 主要功能

- **效率操作**：打字定位、`Ctrl+Z` 復原、ZIP 進度與取消、位址列自動完成。
- **新增選單**：建立資料夾、文字、Markdown、Word、Excel、PPT 文件。
- **子資料夾搜尋**：`Ctrl+Shift+F` 搜尋目前資料夾及其子資料夾的檔名。
- **多頁籤瀏覽**：新增（`Ctrl+T`）、關閉（`Ctrl+W`）、復原剛關閉頁籤
  （`Ctrl+Shift+T`）、複製頁籤、鎖定頁籤、拖曳排序，雙擊頁籤可回上一層目錄，
  並於啟動時還原上次工作階段。
- **1～3 窗格循環**：按 `F3` 或工具列窗格按鈕循環切換 1／2／3 窗格，各窗格維護獨立
  頁籤組與焦點邊框，支援跨窗格複製／移動（`F6`／`Shift+F6`）；可拖曳窗格間隔調整寬度並記憶比例，
  各窗格導覽列右側提供 `×` 按鈕直接關閉該窗格；所有窗格共用一條頁籤列。
- **字級縮放**：`Ctrl + 滑鼠滾輪`、`Ctrl + +`／`Ctrl + -` 即時調整介面字型大小
  （10～22 pt），`Ctrl + 0` 還原預設。
- **緊湊型高資訊密度介面**：依 4 DIP 格線設計工具列、書籤列與 24 DIP 檔案清單列高，
  同畫面可檢視更多項目；支援在清單空白處按住滑鼠左鍵拖曳框選（含 `Ctrl`／`Shift`
  修飾鍵與邊緣自動捲動）。
- **書籤列與 JSON 匯入／匯出**：一鍵釘選目前資料夾，中鍵在新頁籤開啟，支援匯出／
  匯入 JSON 書籤（合併去重或取代模式）。
- **右側預覽窗格**：按 `Alt+P` 切換，即時預覽常見圖片與純文字／程式碼檔案
  （自動安全截斷 64 KB），並顯示檔案中繼資料。
- **獨立顯示模式與 10 款主題**：支援跟隨系統／淺色／深色，搭配「經典藍、黃色護眼、
  森林綠、暮色紫、中性灰、櫻花粉、海洋青、日落橘、緋紅焰、午夜靛」10 款主題即時切換；
  「偏好設定」對話框整合字級、隱藏檔、清單顯示欄位、右鍵系統選項與關於資訊。
- **每目錄排序記憶**：自動記住每個資料夾的排序欄位（名稱／修改日期／類型／大小）
  與方向（升冪／降冪／未排序），切換目錄或重新啟動後自動還原。
- **自訂清單欄位**：拖曳欄位標題可調整欄位順序，於欄位標題按右鍵或「偏好設定」可
  顯示／隱藏修改日期、類型、大小欄位（名稱固定顯示），所有窗格同步並自動記憶。
- **完整檔案操作與互通**：系統原生圖示延遲載入快取、與 Windows 檔案總管互通的
  剪貼簿（複製／剪下／貼上）、拖放、重新命名（`F2`）、資源回收筒刪除（`Delete`）、
  永久刪除二次確認（`Shift+Delete`）、
  系統進度與同名衝突對話框、`FileSystemWatcher` 即時同步。
- **右鍵選單與系統整合**：在項目或清單空白處按右鍵預設開啟 Windows 系統選單（可改為 App 選單），`Shift`＋右鍵開啟另一種。App 選單提供：以系統管理員身分執行、建立複本、複製到／移動到、
  複製路徑與名稱、壓縮成 ZIP／解壓縮、開啟方式、在另一窗格開啟、加入書籤列、
  在此開啟終端機、內容（`Alt+Enter`），並可呼叫含第三方擴充的 Windows 原生
  Shell 右鍵選單。
- **視窗狀態與本機設定**：自動記憶視窗位置、大小與最大化狀態（含多螢幕邊界防呆），
  設定儲存於 `%AppData%\MiniExplorer\settings.json`。

## 系統需求

| 項目 | 需求 |
| --- | --- |
| 作業系統 | Windows 11（Build 22000 以上） |
| 架構 | x64、ARM64 |
| 執行階段 | .NET 10 Desktop Runtime（非 Self-Contained 版本） |
| 開發工具 | .NET 10 SDK、Windows App SDK |

## 下載與執行

1. 前往本專案的 **Releases** 頁面，依系統架構下載
   `MiniExplorer-v<版本>-win-x64.zip` 或 `MiniExplorer-v<版本>-win-arm64.zip`。
2. 解壓縮至任意資料夾（例如 `C:\Tools\MiniExplorer`）。
3. 先安裝對應架構的 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)，
   再執行 `MiniExplorer.exe`。

> 本版本為 **非 Self-Contained**（framework-dependent）發行，需作業系統已安裝 .NET 10
> 桌面執行階段；Windows App SDK 執行階段已隨發行檔一併封裝，無需另外安裝。
>
> 本專案**不提供安裝檔（MSIX／Installer）**，僅提供可攜式 zip。

## 建置與測試

```powershell
# 還原與建置（Debug / x64）
dotnet build MiniExplorer.sln -c Debug -p:Platform=x64

# 執行單元測試
dotnet test tests/MiniExplorer.Tests/MiniExplorer.Tests.csproj -c Debug -p:Platform=x64

# 啟動應用程式（Debug）
dotnet run --project src/MiniExplorer/MiniExplorer.csproj -c Debug -p:Platform=x64

# 發行 x64 非 Self-Contained 可攜版本
dotnet publish src/MiniExplorer/MiniExplorer.csproj -c Release -r win-x64 `
  --self-contained false -p:Platform=x64 -p:WindowsPackageType=None -o publish/win-x64

# 發行 ARM64 非 Self-Contained 可攜版本
dotnet publish src/MiniExplorer/MiniExplorer.csproj -c Release -r win-arm64 `
  --self-contained false -p:Platform=ARM64 -p:WindowsPackageType=None -o publish/win-arm64
```

更完整的建置、測試與發行流程請參閱 [docs/BUILD.md](docs/BUILD.md)。

## 專案結構

```
MiniExplorer.sln
Directory.Build.props        # 共用編譯設定（版本、TFM、警告視為錯誤）
Directory.Packages.props     # Central Package Management
src/MiniExplorer/            # 應用程式（WinUI 3 非封裝）
  Views/                     # MainWindow 與使用者控制項
  ViewModels/                # MVVM ViewModel
  Models/                    # 資料模型與設定結構
  Services/                  # 檔案系統、Shell 互通、主題、設定等服務
  Helpers/                   # 轉換器、格式化與共用工具
  Strings/zh-Hant/           # 繁體中文資源（.resw）
  Styles/                    # 共用樣式與 10 款主題字典
  Assets/                    # 應用程式圖示
tests/MiniExplorer.Tests/    # xUnit 單元測試
docs/                        # 使用、架構、設計與建置文件
```

## 文件

- [使用指南](docs/USER_GUIDE.md)：功能操作、鍵盤快捷鍵與疑難排解。
- [系統架構與技術文件](docs/ARCHITECTURE.md)：分層架構、相依注入、執行緒模型與資料流。
- [系統設計文件](docs/DESIGN.md)：模組職責、資料模型、設定結構、主題與效能設計。
- [建置與發行指南](docs/BUILD.md)：環境建置、測試、發行與 GitHub Release 流程。
- [開發紀錄](docs/DEV_LOG.md)：逐版開發歷程與問題解法。
- [版本異動](CHANGELOG.md) 與 [發行說明](RELEASE_NOTES.md)。

## 授權與隱私

- 本專案採用 [MIT License](LICENSE)。
- 所有檔案操作與設定皆於本機完成，不進行網路傳輸、不收集遙測或個人資料。
- 設定與書籤僅儲存於 `%AppData%\MiniExplorer\settings.json`。
- 安全性問題回報方式請參閱 [SECURITY.md](SECURITY.md)。
