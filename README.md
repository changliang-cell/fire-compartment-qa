# Fire Compartment QA Suite — 防火區劃底盤建置、建照面積詳列計算式與自動化稽核套件

依循台灣**《建築技術規則建築設計施工編》（§79、§79-1、§79-2、§79-3、§83、§85、§86、§76、§242）**與國內大型公共建築、科技廠辦與集合住宅建照審查標準打造，提供**「建置 → 詳列算式 → 唯讀稽核 → 雙格式報表匯出」**一體化解決方案。

---

## 一、三種使用模式（依使用者情境自動選擇）

| 模式 | 適用情境 | 核心工具 | 修改模型行為 |
| --- | --- | --- | --- |
| **1. Revit 原生按鈕外掛**（推薦，免 AI / 免 Node.js） | Revit 2024 / 2025 / 2026 / 2027 使用者一鍵使用 | `revit-addin\dist\install-revit-addin.cmd` → **`防火區劃 QA`** 頁籤 | **法規檢核完全純唯讀（0 Transaction）**；「底盤建置」獨立按鈕經二次確認後於單一 Transaction 執行 |
| **2. Revit MCP + Skill 工作流** | 透過支援 MCP 的 AI 助理直接診斷線上模型 | `skills\fire-compartment-audit\` + `revit-mcp` | 先抽取唯讀幾何快照執行運算；寫回前須使用者確認 |
| **3. 離線通用模式** | 無 Revit 環境時分析 JSON 快照、PDF 或 DWG 圖紙 | `skills\fire-compartment-audit\scripts\fire-audit-engine.mjs` ＋ 手動審查清單 | 完全離線、不連線、不修改原始檔 |

---

## 二、Revit 功能區雙面板功能重點 (`防火區劃 QA`)

### 面板一：法規與圖面檢核（100% 純唯讀、零 Transaction）
- **防火區劃 法規檢核**：開啟 5 分頁視覺化儀表板，支援 `1,500 m²` 嚴格版與 `3,000 m²` 自動滅火折半版（或載入自訂專案 JSON）：
  1. **待修正清單**：`FC-01` ~ `FC-08` 八大群組檢查，雙擊列直接切換視圖並定位縮放至衝突元素。
  2. **分棟分層面積總表**：依 `防火區劃棟別` 與樓層彙整 `C / A / B` 三類區數、面積與**本層面積計算式**。
  3. **垂直豎道跨層累計 (§79-2)**：依 `豎道群組編號` 跨層加總檢查是否 `< 1,500 m²`，並列示空間說明與**逐層展開計算式**。
  4. **執照面積對帳表 (FC-06)**：跨方案比對每層面積並揪出屋突／夾層漏繪。
  5. **建照面積計算式 (詳列算式)**：呈現每處火區之幾何邊界分解式（矩形／三角／梯形／正交分解矩形／內環扣除／含弧邊實測）、Shoelace 誤差對帳、`§79` 折半計算式、`§83` 11F+ 高層檢討與**一鍵複製全文純文字計算式報告**。
- **一鍵匯出雙格式**：
  - **離線互動式 HTML 報告**：零外部 CDN（無 `http://` / `https://`），5 分頁完整篩選加上計算式一鍵複製。
  - **6 工作表原生 `.xlsx` 簽核表**：免安裝 Office COM 即可開啟（總覽、待修正清單、分棟分層總表、豎道跨層累計、執照面積對帳、建照面積計算式清冊）。
- **規則檔 資料夾** ／ **開啟上次 HTML報告**：快速切換自訂 JSON 與瀏覽最新離線報告。

### 面板二：標準底盤建置與圖面寫入（獨立按鈕 ＋ 二次確認 ＋ 單一 Transaction）
點選 **`防火區劃 底盤建置`** 先唯讀預檢模型狀態，確認後於單一 `Transaction`（可 `Ctrl+Z` 一次復原）完成 **11 步驟建置**；亦可直接點選第 5 顆快速按鈕 **`圖面寫入 面積計算式`**，在不改動樣板與配色的前提下只寫入圖面計算式：
1. 綁定 `FireCompartment_SharedParams.txt` 四項共用參數（`防火區劃類型`、`防火區劃棟別`、`豎道群組編號`、`防火區劃計算式`）至 `OST_Areas`。
2. 批次補建模型內尚未建立之「防火區劃面積」缺漏樓層 `AreaPlan`（自訂預設比例，如 `1:300`）。
3. 複製建立精簡面積標籤類型 **`防火區劃標籤`**（僅顯示區劃名稱，防止標籤雜亂重疊）。
4. 建立標準明細表 **`防火區劃面積明細表`**（4 層排序：棟別 → 樓層 → 類型 → 名稱，並含「防火區劃計算式」欄位）。
5. 建立製圖填滿樣式（`鋼` / `對角交叉填充線 3mm` / `<單色填滿>`）與 **`防火區劃標準配色`**（RGB `150 / 180 / 160`）。
6. 建立或更新標準視圖樣板 **`防火區劃面積圖`**（HLR 隱藏線、Coarse 粗略、隱藏 `<區域邊界>`、`ColorFill` 鎖定，**並特意解除「比例 / 方位 / 範圍框 Scope Box」鎖定以利多棟配置**）。
7. 建立純 Revit 圖例視圖 **`防火區劃圖 標示`**（2:1 標準 3 類色塊與法條說明）。
8. 建立多欄式 **`防火區劃法規與計算式檢討`** 視圖（完整呈現法規檢討條文、B 類豎道展開計算式與分棟各層總式，每 26 筆自動分欄）。
9. 自動於各樓層防火區劃平面寫入或原地更新本層合計 **`TextNote` 計算式文字**（支援 `permit_detailed` 建照詳列版與 `a008_compact` 廠房精簡版；嚴守 `\r` 換行與 ASCII `......OK!`，零全形 `\u2026`）。
10. 同步寫入 Area 共用參數 **`防火區劃計算式`**（供 `AreaTag` 與明細表直接帶出單區幾何式）。
11. 於各火區區塊內部中心標註單區幾何計算式 **`TextNote`**（質心定位＋內環避讓＋自動閃避 `AreaTag`，再執行即原地更新）。

---

## 三、規則預設檔 (`schemaVersion: "1.1"`)

兩套位置保持同步（`skills\fire-compartment-audit\rules\` 與 `revit-addin\dist\rules\`）：
1. `tw-fire-strict-1500.preset.json`：無自動滅火 1,500 m² 嚴格基準、11F+ **§83** 檢討（一般 100/200/500、H-2 200/400 m²）、**§86** 廚房檢查、**§79-2 / §242** 遮煙門檢查、幾何公式設定 `formulaStandards`。
2. `tw-fire-sprinkler-3000.preset.json`：依 **§79 第 2 項** 設有效自動滅火設備 1/2 折半免計（`實測面積 × (1 - 1/2) <= 1,500 m²`，等效上限 3,000 m²）；**B 類垂直豎道累計上限仍維持 `< 1,500 m²`**。
3. `project-fire-profile.template.json`：專案自訂基準範本（含 11F+ 用途類組與裝修耐燃等級參數）。

驗證規則檔結構完整性：
```bash
node skills/fire-compartment-audit/scripts/validate-rules.mjs
```

---

## 四、專案資料夾結構

```text
fire-compartment-qa/
├── README.md
├── AGENTS.md
├── rules/AGENTS.md
├── skills/fire-compartment-audit/
│   ├── SKILL.md
│   ├── references/
│   │   ├── 01-tw-building-code-fire.md
│   │   ├── 02-revit-area-scheme-sop.md
│   │   ├── 03-audit-checks-and-reconciliation.md
│   │   └── 04-universal-manual-checklist.md
│   ├── rules/                         # schemaVersion 1.1 規則預設檔
│   └── scripts/
│       ├── fire-audit-engine.mjs      # Node.js 離線稽核與 4 層幾何計算式引擎 + 6 表 XLSX
│       ├── html-reporter.mjs          # 離線 5 分頁 HTML 儀表板產生器
│       ├── validate-rules.mjs         # 規則結構驗證腳本
│       └── verify-fire-audit.mjs      # Node.js 端到端測試驗證
└── revit-addin/
    ├── README.md
    ├── src/                           # .NET 跨版本 C# 原始碼 (R24–R27)
    │   ├── Models/                    # Rules / Result / SetupWizardModels
    │   ├── Engine/                    # Formula / Audit / Evaluator / Setup / HTML / XLSX
    │   ├── UI/                        # WPF 5 分頁稽核視窗、11 步驟底盤精靈與圖面計算式寫入對話框
    │   └── RevitBridge/               # ExternalEvent Thread Bridge
    ├── tests/FireCompartmentQA.Tests/ # .NET 離線單元與匯出測試
    └── dist/                          # 免編譯發佈套件 (2024–2027 + 安裝與移除腳本)
```
