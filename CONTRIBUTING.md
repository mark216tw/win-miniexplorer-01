# 貢獻指南

感謝你願意為 **mini檔案總管（MiniExplorer）** 貢獻！本文件說明本專案的開發慣例與
貢獻流程，協助你快速上手。

## 開發環境

- Windows 11（Build 22000 以上）
- .NET 10 SDK
- Visual Studio 2022（17.12 以上）或 Visual Studio Code + C# Dev Kit
- 工作負載：.NET 桌面開發；使用 WinUI 3 時另需 Windows App SDK

## 取得原始碼並建置

```powershell
git clone https://github.com/mark216tw/win-miniexplorer-01.git
cd win-miniexplorer-01

dotnet build MiniExplorer.sln -c Debug -p:Platform=x64
dotnet test  tests/MiniExplorer.Tests/MiniExplorer.Tests.csproj -c Debug -p:Platform=x64
dotnet run   --project src/MiniExplorer/MiniExplorer.csproj -c Debug -p:Platform=x64
```

## 程式碼慣例

本專案遵循根目錄 [AGENTS.md](AGENTS.md) 的規範，重點如下：

- .NET 10、`net10.0-windows10.0.22000.0`、Nullable 與 `TreatWarningsAsErrors` 全開。
- UI 為 **WinUI 3（非封裝模式）**，MVVM 使用 `CommunityToolkit.Mvvm`
  （`ObservableObject`、`[ObservableProperty]`、`[RelayCommand]`）。
- 相依注入使用 `Microsoft.Extensions.Hosting`，於 `App.xaml.cs` 註冊服務。
- 4 空格縮排；類別／方法用 PascalCase、區域變數用 camelCase、私有欄位用 `_camelCase`。
- 非同步方法以 `Async` 結尾；UI 執行緒不做 I/O。
- 顏色與筆刷定義在 `Styles/Themes/*.xaml`，勿在 XAML 寫死色碼。
- 使用者可見文字以繁體中文為主，並集中於 `Strings/zh-Hant/Resources.resw`。
- 套件版本集中管理於 `Directory.Packages.props`，勿在 `.csproj` 寫死版本。
- 不要留下 `TODO`、除錯輸出（`Console.WriteLine`／`Debug.WriteLine`）或測試假資料。

## 變更流程

1. 先開 Issue 描述問題或需求（若適用）。
2. 從 `main` 建立功能分支，例如 `feature/dual-pane-improvement`。
3. 完成變更並自行驗證：
   - `dotnet build MiniExplorer.sln -c Debug -p:Platform=x64`（0 警告 0 錯誤）
   - `dotnet test ...`（全數通過）
   - `dotnet format --verify-no-changes`
4. 更新 `docs/DEV_LOG.md`（記錄目標、變更、問題與解法、待辦）。
5. 依變更性質更新 `CHANGELOG.md`；使用者可見變更另更新 `RELEASE_NOTES.md`。
6. 功能變更請遞增 `Directory.Build.props` 的 `Version`。
7. 送出 Pull Request，說明動機、作法與測試結果。

## 提交訊息建議

採用精簡的祈使句描述，例如：

```
新增：書籤列支援拖曳排序
修正：切換目錄時清單閃爍
文件：補充系統架構說明
```

## 授權

送出貢獻即表示你同意以本專案的 [MIT License](LICENSE) 授權你的貢獻。
