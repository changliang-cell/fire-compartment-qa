# 防火區劃 QA 套件（`fire-compartment-qa`）

跨電腦可移植的台灣建築防火區劃法規與製圖 QA/QC 套件，依據 **《建築技術規則建築設計施工編》§79、§79-1、§79-2、§79-3、§76、§83–86、§242** 及標準 Revit `Area Scheme`（`防火區劃面積`）製圖規範打造。

支援三種使用方式，無需修改專案即可複製到任何同事電腦使用：
1. **Revit 2024 / 2025 / 2026 / 2027 原生視覺化按鈕外掛（`FireCompartmentQA`）**：免 AI、免 MCP、免安裝 Node.js。
2. **AI + `revit-mcp` 自動化審圖規則套件**：支援 Antigravity、Claude Code、Codex、Gemini CLI。
3. **純離線 PDF／圖面人工審圖檢查表**。

---

## 快速開始（一）：同事電腦一鍵安裝 Revit 視覺化按鈕

1. 解壓縮或開啟本專案資料夾，進入 `revit-addin\dist\`。
2. 先確認已關閉執行中的 Revit，雙擊執行 **`install-revit-addin.cmd`**（支援自動偵測 **Revit 2024 / 2025 / 2026 / 2027**，純 Windows Batch，不依賴 PowerShell 執行原則）。
3. 重新開啟 Revit，功能區上方即會出現 **`防火區劃 QA`** 頁籤，包含兩個功能面板：

| 面板名稱 | 按鈕名稱 | 模式與安全邊界 | 核心功能 |
|---|---|---|---|
| **法規與圖面檢核** | **防火區劃 法規檢核** | **100% 純唯讀**（零 Transaction） | 執行 `FC-01`~`FC-08` 八大群組檢核、分棟分層面積總表、B 類豎道跨層累計（< 1,500 m²）、執照面積跨層對帳、雙擊定位與縮放元素、匯出離線互動 HTML 與 5 工作表 Excel 簽核表 |
| **法規與圖面檢核** | **規則檔 資料夾** | **唯讀開啟目錄** | 開啟 `rules\*.json`，可複製修改為專案專屬標準（例如調整撒水加倍、棟別前綴或執照方案名稱） |
| **法規與圖面檢核** | **開啟上次 HTML報告** | **唯讀開啟檔案** | 以瀏覽器開啟本次工作階段最新匯出的離線互動式 HTML 儀表板 |
| **標準底盤建置** | **防火區劃 底盤建置** | **獨立精靈＋確認後寫入**（單一 Transaction） | 先顯示模型現況預檢，經確認後一鍵綁定 3 項標準共用參數至 `Areas`、建立 4 層排序面積明細表、建立並設定 3 類標準填滿樣式配色方案（`鋼` / `對角交叉填充線 3mm` / `<單色填滿>`） |

> 移除外掛：雙擊執行 `revit-addin\dist\uninstall-revit-addin.cmd` 即可完整移除。

---

## 快速開始（二）：JSON 規則範本選擇與客製

位於 `revit-addin\dist\rules\`（外掛讀取）與 `skills\fire-compartment-audit\rules\`（AI／腳本讀取）：

- **`tw-fire-strict-1500.preset.json`**（**預設**）：採《建築技術規則》§79 嚴格基準 **1,500 m²**（90% 預警 **1,350 m²**），同步檢核 11F+ 高層樓層（100 / 200 / 500 m²）與 B 類豎道跨層累計 `< 1,500 m²`。
- **`tw-fire-sprinkler-3000.preset.json`**：適用於依法全面設置自動撒水設備之區劃（§79 加倍至 **3,000 m²**，90% 預警 **2,700 m²**）。
- **`project-fire-profile.template.json`**：專案客製範本，可自訂 `areaSchemeNamePatterns`、`referenceAreaSchemePatterns`、`buildingPrefixMap`、`highFireLoadKeywords` 與誤差容許值。

驗證任何自訂 JSON 語法是否正確：
```bash
node skills/fire-compartment-audit/scripts/validate-rules.mjs
```

---

## 快速開始（三）：安裝跨電腦 AI 規則技能

若本機具備 Node.js（v18+），可於專案根目錄執行跨平台安裝器：

```bash
# 安裝完整 Antigravity Plugin
node install/install.mjs --target antigravity-plugin

# 安裝至 Antigravity 全域 Skill
node install/install.mjs --target antigravity-skill

# 安裝至 Claude Code / Codex 全域 Skill
node install/install.mjs --target claude
node install/install.mjs --target codex

# 安裝至特定工作專案（不會覆蓋既有 AGENTS.md，除非加 --force）
node install/install.mjs --target project --project-path /path/to/your/project
```

---

## 資料夾結構一覽

```text
fire-compartment-qa/
├── AGENTS.md / CLAUDE.md / GEMINI.md / plugin.json / README.md
├── rules/AGENTS.md                             # 精簡專案層憲章
├── templates/FireCompartment_SharedParams.txt  # Revit 標準 3 項共用參數定義檔
├── install/                                    # 跨平台 AI 規則安裝腳本 (.mjs / .ps1 / .sh)
├── skills/fire-compartment-audit/
│   ├── SKILL.md                                # AI 統一操作技能定義
│   ├── references/                             # 法規手冊、Revit SOP、檢核細則、人工檢查表
│   ├── rules/                                  # JSON 規則範本
│   └── scripts/                                # 零相依 Node.js 檢核與報表驗證腳本
└── revit-addin/
    ├── README.md                               # 外掛安裝、自行編譯與使用說明
    ├── src/                                    # Revit 2024 / 2025 / 2026 / 2027 C# + WPF 原始碼
    ├── tests/FireCompartmentQA.Tests/          # .NET 8 離線法規與報表單元測試
    └── dist/                                   # 免編譯即裝即用發行包 + 2024/2025/2026/2027 DLL + .cmd 安裝器
```
