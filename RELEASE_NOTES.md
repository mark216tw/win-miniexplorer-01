# mini檔案總管 v1.8.13 發行說明

## 本版更新重點

### 修正
- 雙擊 `.bat` 等可執行檔或腳本時，工作目錄改為該檔案所在目錄，不再沿用 mini檔案總管處理序的目前目錄。
- 以系統管理員身分執行（UAC 提權）時同樣帶入檔案所在目錄；`cmd.exe` 提權後由 Windows 切回 `System32` 屬作業系統行為。

## 下載檔案

- `MiniExplorer-v1.8.13-win-x64.zip`：x64 非 Self-Contained 可攜版本。
- `MiniExplorer-v1.8.13-win-arm64.zip`：ARM64 非 Self-Contained 可攜版本。
- 不提供安裝檔（MSIX／Installer），請解壓縮後執行 `MiniExplorer.exe`。

## 系統需求

- Windows 11（x64 或 ARM64）
- 對應架構的 .NET 10 Desktop Runtime
