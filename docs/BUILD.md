# 建置與發行指南

本文件說明 **mini檔案總管（MiniExplorer）** 的開發環境、建置、測試、發行與
GitHub Release 流程。

## 1. 環境需求

| 項目 | 版本／說明 |
| --- | --- |
| Windows | 11（Build 22000 以上）x64／ARM64 |
| .NET SDK | .NET 10 SDK（`10.0.404` 已驗證） |
| 執行階段 | .NET 10 Desktop Runtime（執行非 Self-Contained 版本時） |
| IDE | Visual Studio 2022（17.12+）或 VS Code + C# Dev Kit |
| 選用 | Windows App SDK、Windows Terminal（「在此開啟終端機」功能） |

確認環境：

```powershell
dotnet --version
dotnet --list-sdks
dotnet --list-runtimes
```

## 2. 還原與建置

```powershell
# 還原套件
dotnet restore MiniExplorer.sln -p:Platform=x64

# 建置 Debug / x64
dotnet build MiniExplorer.sln -c Debug -p:Platform=x64
```

- 專案啟用 `TreatWarningsAsErrors`，建置必須為 **0 警告 0 錯誤**。
- 版本設定集中於 `Directory.Build.props`，套件版本集中於 `Directory.Packages.props`。

## 3. 執行應用程式

```powershell
dotnet run --project src/MiniExplorer/MiniExplorer.csproj -c Debug -p:Platform=x64
```

## 4. 單元測試

```powershell
dotnet test tests/MiniExplorer.Tests/MiniExplorer.Tests.csproj -c Debug -p:Platform=x64
```

測試涵蓋：檔案系統列舉與隱藏檔過濾、位元組格式化、路徑與檔名驗證、設定往返與
損毀回退、書籤合併／取代匯入、頁籤導覽歷史、篩選排序、原地更新、批次更新通知、
頁籤鎖定與工作階段還原。

## 5. 程式碼格式檢查

```powershell
dotnet format --verify-no-changes
```

若需自動修正：

```powershell
dotnet format
```

## 6. 發行 x64／ARM64 非 Self-Contained 可攜版本

本專案**不提供安裝檔**，僅提供可攜 zip。以下為非 Self-Contained（framework-dependent）
發行，需使用者自行安裝對應架構的 .NET 10 Desktop Runtime；Windows App SDK 已隨發行封裝。

```powershell
# x64
dotnet publish src/MiniExplorer/MiniExplorer.csproj `
  -c Release `
  -r win-x64 `
  --self-contained false `
  -p:Platform=x64 `
  -p:WindowsPackageType=None `
  -o publish/win-x64

# ARM64
dotnet publish src/MiniExplorer/MiniExplorer.csproj `
  -c Release `
  -r win-arm64 `
  --self-contained false `
  -p:Platform=ARM64 `
  -p:WindowsPackageType=None `
  -o publish/win-arm64
```

發行後確認 `publish/win-x64/MiniExplorer.exe` 與 `publish/win-arm64/MiniExplorer.exe` 存在。
`publish/` 已列入 `.gitignore`，不會被提交。

打包為 zip（版本請對應 `Directory.Build.props`）：

```powershell
$version = "1.8.12"
Compress-Archive -Path "publish\win-x64\*" `
  -DestinationPath "publish\MiniExplorer-v$version-win-x64.zip" -Force
Compress-Archive -Path "publish\win-arm64\*" `
  -DestinationPath "publish\MiniExplorer-v$version-win-arm64.zip" -Force
```

> 若需要完全免安裝執行階段，可改用 `--self-contained true`（體積較大），
> 但官方 Release 僅提供非 Self-Contained 版本。

## 7. GitHub Release 流程

```powershell
# 建立並推送標籤
git tag v1.2.0
git push origin v1.2.0

# 建立 Release 並上傳 zip（使用 GitHub CLI）
gh release create v1.8.12 `
  "publish\MiniExplorer-v1.8.12-win-x64.zip" `
  "publish\MiniExplorer-v1.8.12-win-arm64.zip" `
  --title "mini檔案總管 v1.8.12" `
  --notes-file RELEASE_NOTES.md `
  --target main
```

- Release 資產上傳 x64 與 ARM64 非 Self-Contained zip，不提供安裝檔。
- 發行說明以 `RELEASE_NOTES.md` 為主。
- 專案為私人儲存庫，Release 亦僅限具權限者存取。

## 8. 版本規則

- 版本欄位位於 `Directory.Build.props`：
  - `Version`：`主.次.修`
  - `AssemblyVersion`：主次版變更時才調整
  - `FileVersion`：對應 `Version`
- 每次功能變更遞增版本，並更新 `CHANGELOG.md`（必要時更新 `RELEASE_NOTES.md`）。
- 開發紀錄寫入 `docs/DEV_LOG.md`。

## 9. 常見建置問題

| 症狀 | 原因與解法 |
| --- | --- |
| `NETSDK1135`：SupportedOSPlatformVersion 高於 TargetPlatformVersion | 將 TFM 設為 `net10.0-windows10.0.22000.0` 對應 Windows 11 最低平台 |
| `MVVMTK0045` / `MVVMTK0034`（AOT 相容性警告視為錯誤） | 使用 C# `partial` 屬性宣告 `[ObservableProperty]`，避免欄位式宣告 |
| `MVVMTK0007`：`[RelayCommand]` 簽章不符 | 移除不適用的 `[RelayCommand]`，或改為 `void`／`Task` 正確簽章 |
| WinUI 找不到資源字典 | 確認 `ms-appx:///Styles/...` 路徑與 `App.xaml` 合併字典正確 |
| 發行後啟動失敗 | 確認已安裝對應架構的 .NET 10 Desktop Runtime（x64／ARM64） |

## 10. 清理

```powershell
dotnet clean MiniExplorer.sln -c Debug -p:Platform=x64
Remove-Item -Recurse -Force src\MiniExplorer\bin, src\MiniExplorer\obj, publish -ErrorAction SilentlyContinue
```
