---
name: fire-compartment-audit
description: 台灣建築防火區劃 QA/QC 與標準 Revit Area Scheme 作業技能。依據《建築技術規則建築設計施工編》§79、§79-1、§79-2、§79-3、§76、§83-86、§242 與標準 A/B/C 分類、3 項共用參數、三類填滿樣式及跨方案執照面積對帳規則，支援 AI+MCP 自動檢核、Revit 原生視覺化外掛及無 MCP 人工審圖。當使用者提到防火區劃、火區、垂直豎道區劃、一小時防火時效、1500m²、§79 或防火區劃面積圖時啟用。
---

# 防火區劃 QA/QC 統一操作技能（`fire-compartment-audit`）

## 1. 模式判斷與執行優先序

收到防火區劃檢核或建置需求時，依環境自動選擇執行模式：

1. **有 Revit 本機環境（免 AI 視覺按鈕）**：
   - 指引使用者開啟 Revit 功能區頁籤 **`防火區劃 QA`** → **`防火區劃 法規檢核`**（純唯讀），或 **`防火區劃 底盤建置`**（需先建置參數／明細表／配色時）。
2. **AI + `revit-mcp` 環境**：
   - 先讀取 [references/01-tw-building-code-fire.md](./references/01-tw-building-code-fire.md) 與 [references/02-revit-area-scheme-sop.md](./references/02-revit-area-scheme-sop.md)。
   - 以唯讀工具查詢模型之 `AreaScheme`、`Areas`（`OST_Areas`）、`AreaTags`、`ViewPlan`（`AreaPlan`）、`TextNote`、`ColorFillScheme` 與門窗類型參數。
   - 將快照輸入 `scripts/fire-audit-engine.mjs`（或參照 [references/03-audit-checks-and-reconciliation.md](./references/03-audit-checks-and-reconciliation.md)）執行 `FC-01` ~ `FC-08`，並產出 HTML／Excel／Markdown 報告。
3. **無 MCP 環境（PDF / CAD / Excel / 截圖審圖）**：
   - 直接套用 [references/04-universal-manual-checklist.md](./references/04-universal-manual-checklist.md) 進行人工逐項檢核。

---

## 2. 規則設定檔選用原則

- **預設（嚴格無撒水基準）**：[rules/tw-fire-strict-1500.preset.json](./rules/tw-fire-strict-1500.preset.json) — 一般水平區劃上限 `1,500 m²`（90% 預警 `1,350 m²`）、B 類豎道跨層累計 `< 1,500 m²`、11F+ 高層檢討開啟。
- **全區自動撒水加倍基準**：[rules/tw-fire-sprinkler-3000.preset.json](./rules/tw-fire-sprinkler-3000.preset.json) — 一般水平區劃上限 `3,000 m²`（90% 預警 `2,700 m²`）。
- **專案客製化**：複製 [rules/project-fire-profile.template.json](./rules/project-fire-profile.template.json) 修改，並務必執行：
  ```bash
  node skills/fire-compartment-audit/scripts/validate-rules.mjs <custom-rules.json>
  ```

---

## 3. 安全與模型編輯紅線

1. **檢核階段零 Transaction**：任何查詢、對帳與報表產出皆不得修改或儲存模型。
2. **底盤寫入前置檢查**：僅在使用者明確同意建立共用參數、明細表或配色方案時才寫入模型，並使用隨附標準檔 [../../templates/FireCompartment_SharedParams.txt](../../templates/FireCompartment_SharedParams.txt)（包含正確 GUID）。
3. **修改邊界線必守 SOP**：若協助使用者編修面積邊界線，**務必先建立新邊界線，再刪除舊邊界線**，以免 Area 成為未放置／未封閉狀態觸發 Revit 鎖死對話框；亦不得誤刪 `<房間分隔>` 線。
4. **整併而非室室切割**：相鄰空間若無 1 小時防火牆＋60A/60B 防火門或防火捲門區隔，必須合併為同一 `C` 類區劃，不得把室內房間面積表直接當作防火區劃圖。
