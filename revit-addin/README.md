# FireCompartmentQA — Revit 2024 / 2025 / 2026 / 2027 原生防火區劃視覺化按鈕外掛

免 AI、免 MCP、免安裝 Node.js！透過 `revit-addin\dist\install-revit-addin.cmd` 即可在任何同事電腦上為 Revit 2024 / 2025 / 2026 / 2027 安裝獨立的功能區頁籤 **`防火區劃 QA`**。

---

## 一、快速安裝（免編譯）

1. 先關閉執行中的 Autodesk Revit。
2. 雙擊執行 **`revit-addin\dist\install-revit-addin.cmd`**（自動偵測並部署至 Revit 2024 / 2025 / 2026 / 2027 的 `%APPDATA%\Autodesk\Revit\Addins\<版本>\`）。
3. 重新開啟 Revit，點選上方頁籤 **`防火區劃 QA`**。

---

## 二、功能區四顆按鈕與安全隔離說明

### 面板一：法規與圖面檢核（**100% 純唯讀、零 Revit Transaction**）
1. **防火區劃 法規檢核**：開啟可懸浮視覺化儀表板，支援切換 `1,500 m²` 嚴格版與 `3,000 m²` 撒水版（或瀏覽自訂 JSON）、自動／手動指定「防火區劃方案」與「執照對帳方案」，執行 `FC-01` ~ `FC-08` 八大群組檢查：
   - **待修正清單**：即時篩選嚴重度（`BLOCKER` / `WARNING` / `INFO`）與群組，**雙擊任一列可切換視圖並定位縮放元素**。
   - **分棟分層面積總表**：自動依 `防火區劃棟別` 與樓層彙整 `C / A / B` 三類區數與面積。
   - **垂直豎道跨層累計 (§79-2)**：依 `豎道群組編號` 跨層加總檢查是否 `< 1,500 m²`，雙擊可一次選取整組多樓層豎道 Area；同步揪出單層孤立誤植與 `垂直束道` 錯字。
   - **執照面積對帳表 (FC-06)**：跨方案比對每層面積與漏層（如屋突層漏繪）。
   - **一鍵匯出**：支援產出零外部相依離線互動式 HTML 報告與 5 工作表原生 `.xlsx` 簽核表。
2. **規則檔 資料夾**：一鍵開啟 `rules\`，可複製編輯為專案專屬規則 JSON。
3. **開啟上次 HTML報告**：以系統預設瀏覽器快速重開最新匯出之 HTML 儀表板。

### 面板二：標準底盤建置（**獨立按鈕 ＋ 二次確認 ＋ 單一 Transaction**）
4. **防火區劃 底盤建置**：開啟「標準底盤建置精靈」：
   - 先唯讀預檢模型之 `防火區劃面積` AreaScheme、3 項共用參數、4 層排序面積明細表與 3 類 ColorFill 配色狀態。
   - 若尚未手動建立 `防火區劃面積` AreaScheme，視窗會提示 Revit 操作步驟（因 Revit API 規範無法由程式從零新增 AreaScheme）。
   - 使用者勾選並按下 **「✓ 確認並執行底盤建置」** 且再次確認後，於單一 `Transaction` 內執行（可隨時 `Ctrl+Z` 復原）：
     - 綁定 `FireCompartment_SharedParams.txt` 之 3 項共用參數（`防火區劃類型`、`防火區劃棟別`、`豎道群組編號`）至 `OST_Areas`。
     - 建立 4 層排序標準面積明細表 `防火區劃面積明細表`（棟別 → 樓層 → 類型 → 名稱）。
     - 建立製圖填滿樣式（`鋼` / `對角交叉填充線 3mm` / `<單色填滿>`）並設定 `防火區劃標準配色`（RGB `150` / `180` / `160`），可選直接套用至既有火區平面視圖。

---

## 三、開發者自行編譯與離線測試

需求：.NET 10 SDK（支援跨目標編譯 Revit 2024 `net48`、2025 `net8.0-windows`、2026 `net8.0-windows`、2027 `net10.0-windows`；僅編譯 2024–2026 時具備 .NET 8 SDK 即可）。

```bash
dotnet build revit-addin/src/FireCompartmentQA.csproj -c Release.R24
dotnet build revit-addin/src/FireCompartmentQA.csproj -c Release.R25
dotnet build revit-addin/src/FireCompartmentQA.csproj -c Release.R26
dotnet build revit-addin/src/FireCompartmentQA.csproj -c Release.R27
dotnet run --project revit-addin/tests/FireCompartmentQA.Tests/FireCompartmentQA.Tests.csproj
```
