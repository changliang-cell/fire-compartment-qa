# Fire Compartment QA Suite — 開發規範與核心鐵律

1. **檢核純唯讀（0 Revit Transaction）**：`FireCompartmentAuditEngine.cs`、`FireRuleEvaluator.cs`、`FireAreaFormulaEngine.cs` 與 `skills/fire-compartment-audit/scripts/fire-audit-engine.mjs` 絕不可執行任何寫入或建立 `Transaction`。
2. **底盤建置隔離**：9 步驟底盤建置工具只能經由獨立按鈕 **`防火區劃 底盤建置`**（二次確認 ＋ 單一 `Transaction` 可復原）觸發，不得與法規檢核混用。
3. **台灣《建築技術規則建築設計施工編》強制準則**：
   - §79 一般區劃 `≤ 1,500 m²`（90% = `1,350 m²` 預警）；第 2 項自動滅火設備 1/2 免計（`實測 × (1 - 1/2) <= 1,500 m²`，等效 3,000 m²）。
   - **§83**（11F+ 高層區劃縮小，切勿誤植為 §79 第 2 項）：依類組與室內裝修耐燃等級檢討一般 `100/200/500 m²`、H-2 住宅 `200/400 m²`，並支援設自動滅火折半。
   - §79-2 B 類垂直豎道跨各連通層累計投影面積須嚴格 **`< 1,500 m²`**（`90% = 1,350 m²` 預警），且電梯道及管道間維修門應具 1hr 防火時效與遮煙性能。
   - §79-3 / §85 / §86 / §76 / §242：外牆突出 50 cm／90 cm 防護與帷幕牆塞縫、貫穿部填塞與防火閘門、**B-3 商業廚房強制 1hr 單獨區劃**、F60A/F60B 標示與高層電梯間走廊防災區劃。
4. **建照「詳列計算式」準則**：
   - 單區算式須先簡化共線冗餘點再依矩形 / 三角 / 梯形 / 正交分解矩形 / 內環扣除展開，並以 Shoelace 對帳實測面積誤差 `<= 0.05 m²`；含弧邊或不規則多邊形一律誠實標註依模型實測。
   - 所有輸出予 Revit `TextNote` 之文字一律只用 `\r` 換行與半形 **`......OK!`** / **`......NG!`**，嚴禁全形 `\u2026`（`…`）。
5. **跨平台與完全離線**：HTML 報告禁止任何 `http://` / `https://`；原生 6 工作表 `.xlsx` 匯出不得依賴 Excel COM 或第三方二進位封裝。
6. **禁止專案與本機路徑寫死**：不可於程式碼或文件硬編碼任何使用者帳號或特定建築工程客戶名稱。
7. **雙引擎同步驗證**：`skills/fire-compartment-audit/rules/` 與 `revit-addin/dist/rules/`（`schemaVersion: "1.1"`）必須保持一致；任何改動皆須同時通過 `validate-rules.mjs`、`verify-fire-audit.mjs` 與 `dotnet run` C# 測試。
