---
name: fire-compartment-audit
description: >
  台灣建築專案《建築技術規則》§79 / §79-1 / §79-2 / §79-3 / §83 / §85 / §86 / §242 防火區劃標準化建置、
  建照送審面積「詳列計算式」產生與自動化稽核工具。支援三種運作模式：
  (1) Revit 原生視覺化按鈕外掛（Revit 2024–2027，純唯讀檢核 + 9 步驟單一 Transaction 底盤精靈），
  (2) Revit MCP 線上檢核與修復，
  (3) 離線 JSON 快照與 Node.js / PDF 通用檢核。
---

# Fire Compartment Audit & Construction Skill

## 運作模式分流（Routing）

1. **使用者在電腦上直接操作 Revit（優先推薦）**
   - 引導使用 `revit-addin\dist\install-revit-addin.cmd` 部署原生增益集，開啟功能區頁籤 **`防火區劃 QA`**。
   - **建置面**：使用 **`防火區劃 底盤建置`**（9 步驟單一 Transaction：共用參數、批次補建缺漏樓層 AreaPlan、`防火區劃標籤`、4 層排序明細表、ColorFill、`防火區劃面積圖` 樣板並解鎖比例/方位/Scope Box、`防火區劃圖 標示` 純圖例、`防火區劃法規與計算式檢討` 總表、各層 `TextNote` 詳列計算式）。
   - **檢核面**：使用 **`防火區劃 法規檢核`**（純唯讀，含「建照面積計算式」第 5 分頁、雙擊視圖定位與 6 工作表 `.xlsx` / 離線 HTML 匯出）。
2. **透過 Revit MCP 進行自動化診斷與修改**
   - 依 `references/02-revit-area-scheme-sop.md` 透過 `query_elements` / `get_element_geometry` 讀取 `Area` 與邊界頂點快照後，呼叫 `skills/fire-compartment-audit/scripts/fire-audit-engine.mjs` 產出檢核與計算式報告；任何寫回動作前必須先向使用者確認。
3. **無 Revit 環境（離線模型快照 JSON 或人工審查 PDF / CAD）**
   - 有 JSON 快照時：執行 `node skills/fire-compartment-audit/scripts/fire-audit-engine.mjs --input <snapshot.json> --rules <rules.json> --out-dir <out>`，產出離線 HTML 與 6 工作表 `.xlsx`。
   - 僅有 PDF / DWG 圖說時：依 `references/01-tw-building-code-fire.md` 與 `references/04-universal-manual-checklist.md` 執行手動圖紙審查。

## 核心規則驗證腳本

- `node skills/fire-compartment-audit/scripts/validate-rules.mjs`：驗證規則 JSON（`schemaVersion: "1.1"`）與中英欄位完整性。
- `node skills/fire-compartment-audit/scripts/verify-fire-audit.mjs`：執行離線 Node.js 幾何拆解計算式、§79/§83/§86/§79-2 稽核及 6 工作表 `.xlsx` / 離線 HTML 驗證。

## 安全紅線

- **純唯讀稽核保證**：`FireCompartmentAuditEngine`、`FireRuleEvaluator`、`FireAreaFormulaEngine` 與 `fire-audit-engine.mjs` 嚴禁產生任何 `Transaction` 或修改模型。
- **誠實幾何拆解**：含弧邊或複雜多邊形之區劃只可誠實標註「依 Revit 面積實測」，並以 Shoelace 公式對帳差值 `≤ 0.05 m²`，絕不偽造假乘式。
- **文字格式規範**：產出予 Revit `TextNote` 之文字一律採用 `\r` 換行與 ASCII **`......OK!`** / **`......NG!`**，嚴禁 `\u2026`（`…`）。
