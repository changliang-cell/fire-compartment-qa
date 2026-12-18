# 防火區劃八大檢核項目（`FC-01` ~ `FC-08`）與跨表對帳規格

本文件定義 `FireCompartmentQA` Revit 外掛與 `scripts/fire-audit-engine.mjs` 所執行之八組確定性檢核規則、嚴重度判定邏輯與修正路線圖。

---

## `FC-01`｜面積方案、共用參數與幾何健康（Foundation & Health）

| 檢核碼 | 條件與公式 | 嚴重度 | 建議處置 |
|---|---|---|---|
| `FC-01-SCHEME` | 模型內找不到符合 `areaSchemeNamePatterns` 之 `AreaScheme` | `BLOCKER` | 至 Revit「面積與體積計算 → 面積配置」建立 `防火區劃面積`（註：Revit API 無法從零建立全新 `AreaScheme`，必須於介面建立） |
| `FC-01-PARAM` | 缺少任一標準共用參數綁定（`防火區劃類型` / `防火區劃棟別` / `豎道群組編號`）於 `OST_Areas` | `WARNING` | 點擊「防火區劃 底盤建置」按鈕自動綁定 `FireCompartment_SharedParams.txt` |
| `FC-01-ALIAS` | 使用舊案參數名 `空間類型` 替代 `防火區劃類型` | `INFO` | 引擎已自動相容讀取，建議逐步整併為標準參數 `防火區劃類型` |
| `FC-01-UNPLACED` | 火區 `Area` 未圍閉、冗餘重疊或 `Area <= 0 m²` | `BLOCKER` | 檢查 `<區域邊界>` 是否斷開或存在多餘重疊 Area，確認「先建新線、再刪舊線」後清理無效 Area |
| `FC-01-TYPO` | `防火區劃類型` 出現 `垂直束道` 或 `垂直數道` 等常見錯字 | `BLOCKER` | 立即更正為標準值 `垂直豎道區劃`（否則明細表與配色無法歸類） |
| `FC-01-UNKNOWN-TYPE` | `防火區劃類型` 空白或不在 `A / B / C` 標準詞彙與別名表內 | `BLOCKER` | 依空間性質填入三種標準類型之一 |

---

## `FC-02`｜§79 C 類「一小時防火時效」水平面積上限與 11F+ 高層檢討

- **有效上限計算**：
  - `effectiveLimit = generalLimitSqm * (sprinklerDoublingEnabled ? sprinklerMultiplier : 1.0)`
  - 預設嚴格基準：`1,500 m²`（90% 預警 `1,350 m²`）；撒水基準：`3,000 m²`（90% 預警 `2,700 m²`）。
  - 11F+ 高層基準：`highRiseLimit = limitNonCombustibleSqm (500 m²) * (highRiseRules.sprinklerDoubling ? sprinklerMultiplier : 1.0)`。

| 檢核碼 | 條件與公式 | 嚴重度 | 法規依據 | 建議處置 |
|---|---|---|---|---|
| `FC-02-OVER` | `C` 類單區 `areaSqm > effectiveLimit` | `BLOCKER` | §79 | 沿實體 1hr 防火牆＋60A/60B 防火門或防火捲門切割為 `C1, C2` |
| `FC-02-WARN` | `effectiveLimit * warnRatio <= areaSqm <= effectiveLimit` | `WARNING` | §79 | 面積已達 90% 上限（例如 ≥ 1,350 m²），複核細設修改空間是否足夠 |
| `FC-02-HIGHRISE` | `highRiseRules.enabled == true` 且 `floorNumber >= 11`（不含屋突 R1F/RF）且 `areaSqm > highRiseLimit` | `WARNING` | §79 第 2 項 / §242 | 確認本層室內裝修等級（100/200/500 m²，撒水加倍）或法規例外依據 |
| `FC-02-MICRO` | 同棟同層 `C` 類區劃數 ≥ 6 且均面積 `< 150 m²` | `INFO` | 製圖整併原則 | 檢查是否把一般室內房間直接當作防火區劃；無實體防火牆阻隔之鄰接房間應整併計算 |

---

## `FC-03`｜§79-2 B 類「垂直豎道區劃」跨層累計與誤分類檢查

- **群組分組鍵**：`(Building || "未分棟") + "::" + (ShaftGroup || FallbackFromName)`。

| 檢核碼 | 條件與公式 | 嚴重度 | 法規依據 | 建議處置 |
|---|---|---|---|---|
| `FC-03-SUM-OVER` | 同群組跨層累計面積 `cumulativeAreaSqm >= verticalShaftMaxCumulativeSqm`（`1,500 m²`） | `BLOCKER` | §79-2 | 依 §79-2 檢討於井內適度層高設置 1hr 防火樓地板區劃分隔或縮減水平井道面積 |
| `FC-03-SUM-WARN` | `verticalShaftMaxCumulativeSqm * warnRatio <= cumulativeAreaSqm < 1,500 m²` | `WARNING` | §79-2 | 豎道跨層累計達 90%（`≥ 1,350 m²`），確認是否尚有連通梯間或管道漏計 |
| `FC-03-ISOLATED` | `flagSingleFloorIsolatedShaft == true` 且該 `(Building, ShaftGroup)` 僅出現於 1 個樓層 | `WARNING` | §79-2 | 確認是否為屋突單層空間／局部前室誤歸 `B` 類；非多層貫穿豎道應改列 `C` 類 |
| `FC-03-NO-GROUP` | `B` 類面積未填寫 `豎道群組編號` | `WARNING` | §79-2 / SOP | 補齊 `豎道群組編號`（連通雙井應填相同群組如 `B22_23`）以確保跨層正確合計 |

---

## `FC-04`｜§79-1 A 類「停車空間／大空間自成區劃」與高火災負荷機電空間

| 檢核碼 | 條件與公式 | 嚴重度 | 法規依據 | 建議處置 |
|---|---|---|---|---|
| `FC-04-A-MISMATCH` | `A` 類 `Name`/`Comments` 包含辦公、客房、走廊、廁所等一般居室字樣且未含停車/車道/場館/廠房字樣 | `WARNING` | §79-1 | 非大空間特殊用途不得以 `A` 類規避 1,500 m² 限制，請核實建築設計圖 |
| `FC-04-HIGH-FIRE-LOAD` | `C` 類大面積（`> 300 m²`）之 `Comments` 內含高火載關鍵字（變電、發電機、儲油、鍋爐、中央廚房、垃圾處理等） | `WARNING` | §79 / §79-3 | 確認該高火載機電／廚房空間是否已獨立設 1hr 防火牆及 60A/B 防火門並切出為獨立 `C` 區劃 |

---

## `FC-05`｜`A/B/C` 編碼格式、重複編號與備註清潔度

| 檢核碼 | 條件與公式 | 嚴重度 | 建議處置 |
|---|---|---|---|
| `FC-05-DUP-NAME` | 同棟同樓層存在兩個以上相同 `Name` 之防火區劃 Area | `BLOCKER` | 重新依序編碼，避免標籤與明細表對照混淆 |
| `FC-05-NAMING` | `Name` 不符對應類型的 `C` / `A` / `B` 正規表達式 | `WARNING` | 建議調整為 `<前綴><C\|A\|B><序號>` 標準簡碼 |
| `FC-05-VERBOSE-NAME` | `Name.Length > maxAreaNameLength`（預設 `14` 字元） | `INFO` | 將房間說明移入 `Comments`（備註），保持平面圖標籤精簡不重疊 |

---

## `FC-06`｜執照／參考面積方案跨方案面積對帳（Reconciliation）

若模型同時存在執照或樓地板參考面積方案（如 `建築樓地板面積`、`執照面積`、`總樓地板面積`、`Gross Building`）：

| 檢核碼 | 條件與公式 | 嚴重度 | 建議處置 |
|---|---|---|---|
| `FC-06-MISSING-FLOOR` | 參考方案於某樓層面積 `> 10 m²`，但防火區劃方案於該樓層總面積 `== 0` | `BLOCKER` | 常見於屋突層（`R1F`/`R2F`/`RF`）或夾層漏繪防火區劃圖，立即補建該層 AreaPlan 與 Area |
| `FC-06-DRIFT` | 同樓層 `|FireArea - RefArea| > maxAreaDiffSqm (20 m²)` 且 `diffPercent > maxAreaDiffPercent (2.0%)` | `WARNING` | 可能為平面變更後未更新防火區劃底圖，或陽台／戶外梯／挑空漏扣或錯計，請逐區覆核面積界線 |

---

## `FC-07`｜§76 防火門窗標註完整度預檢

| 檢核碼 | 條件與公式 | 嚴重度 | 建議處置 |
|---|---|---|---|
| `FC-07-DOOR-RATING` | 模型中類型或族群名稱含 `防火`、`60A`、`60B`、`F60` 之門窗實例，其 `Fire Rating`（防火時效）參數空白 | `WARNING` | 補齊門窗類型 `Fire Rating`（如 `F60A` / `F60B`），以利法規查核與門窗表連動 |

---

## `FC-08`｜圖面視覺、圖例、標籤重疊與手打文字同步

| 檢核碼 | 條件與公式 | 嚴重度 | 建議處置 |
|---|---|---|---|
| `FC-08-VIEW-TEMPLATE` | 屬於防火區劃方案之非樣板平面視圖未套用任何 `ViewTemplate` | `WARNING` | 套用標準 `防火區劃面積圖` 視圖樣板（HLR、Coarse） |
| `FC-08-BOUNDARY-VIS` | 已放上圖紙之正式出圖火區平面視圖仍顯示 `<區域邊界>`（`OST_AreaSchemeLines`） | `WARNING` | 於視圖樣板隱藏 `<區域邊界>`，維持灰階填充輪廓整潔 |
| `FC-08-COLORFILL` | 火區視圖未套用 `ColorFillScheme`，或配色參數非 `防火區劃類型`，或出現缺色／同色碰撞 | `WARNING` | 透過「底盤建置」或配色方案介面設定標準 3 類填滿與灰階 |
| `FC-08-UNTAGGED` | 火區視圖上放置之有效 `Area` 數量大於該視圖 `AreaTag` 數量，存在漏標區劃 | `WARNING` | 補上 `防火區劃標籤`（僅顯示 Name） |
| `FC-08-TAG-OVERLAP` | 同視圖兩枚 `AreaTag` 座標過近（圖紙空間換算 `< 3.5 mm`），核心區標籤互壓 | `WARNING` | 微調或拉開重疊標籤位置，避免列印字跡交疊無法辨識 |
| `FC-08-NO-LEGEND` | 全模型缺乏名稱含 `防火區劃` 之純 Revit `Legend` 視圖 | `INFO` | 建立標準 `防火區劃圖 標示` 純圖例視圖（3 個 2:1 矩形色塊） |
| `FC-08-TEXT-ELLIPSIS` | 火區圖面或圖紙內 `TextNote` 含有全形刪節號 `…`（`\u2026`） | `WARNING` | 改為半形點號 `......OK!`，避免部分 CAD/PDF 字型顯示 `?` |
| `FC-08-TEXT-DRIFT` | `TextNote` 含面積加總字樣與 `㎡`/`m²` 數字，但該數字與同圖樓層明細表面積差距 `> 5 m²` | `WARNING` | 手打說明文字已與模型最新面積脫節，請同步更新（建議盡量以明細表呈現數據） |
