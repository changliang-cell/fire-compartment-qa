# 防火區劃自動化檢核項清單 (`FC-01` ~ `FC-08`) 與公式驗證規則

> 所有檢核項目皆於唯讀快照上運算（C# `FireRuleEvaluator` 與 Node.js `fire-audit-engine.mjs` 雙引擎同規實作），保證 **0 Revit Transaction**。

---

## 一、`schemaVersion: "1.1"` 規則設定結構重點

規則檔案位於 `skills/fire-compartment-audit/rules/`（與 `revit-addin/dist/rules/` 同步），包含 `tw-fire-strict-1500.preset.json`、`tw-fire-sprinkler-3000.preset.json`、`project-fire-profile.template.json`：

- `highRiseRules`（**§83**）：支援 `floorThreshold`（預設 11）、`occupancyGroup`（`"general"` / `"H-2"`）、`finishGrade`（`"general"` / `"nonCombustibleAbove120cm"` / `"nonCombustibleAll"`）、`limitH2UnfinishedSqm`（200）、`limitH2FlameRetardantSqm`（400）、`sprinklerDoubling`。
- `kitchenKeywords`（**§86 第 2 款**）：偵測 B-3 商業廚房／中央廚房是否單獨劃設為獨立 1 小時防火區劃。
- `fireDoorCheck`（**§76 / §79-2 / §242**）：除檢查一般防火門等級標示，另設 `smokeCheckEnabled`、`smokeLocationPattern`（昇降機／電梯／安全梯／排煙／管道間／檢修門）、`smokeRatingPattern`（遮煙／smoke／60A／F60A／60B／F60B）。
- `formulaStandards`：控制小數位數（`decimals: 2`）、共線/直角角度容差（`angleToleranceDeg: 1.0`）、算式與實測面積對帳容差（`areaToleranceSqm: 0.05`）、單位（`m²`）、正交水平條矩形拆解（`enableOrthogonalDecomposition: true`）、內環扣除（`includeInnerLoopDeduction: true`）與預設格式（`defaultFormulaStyle: "permit_detailed"`）。

---

## 二、`FC-01` ~ `FC-08` 完整檢核代碼表

### `FC-01` Revit 底盤、共用參數與幾何健康
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-01-SCHEME` | `BLOCKER` | 模型找不到符合規則之防火區劃 `AreaScheme` |
| `FC-01-PARAM` | `WARNING` | `OST_Areas` 缺少三項必要共用參數之綁定 |
| `FC-01-ALIAS` | `INFO` | 模型使用了參數或分類別名（如「空間類型」而非「防火區劃類型」） |
| `FC-01-UNPLACED` | `BLOCKER` | 未放置或面積 ≤ 0 之無效 Area（含未封閉邊界） |
| `FC-01-TYPO` | `BLOCKER` | 分類或備註含錯字（如「垂直束道」「垂直數道」「垂直樹道」） |
| `FC-01-UNKNOWN-TYPE` | `BLOCKER` | `防火區劃類型` 無法對應 C / A / B 任一標準分類 |

### `FC-02` C 類一般區劃與高層專章面積（§79 / §83）
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-02-OVER` | `BLOCKER` | C 類單區超過適用上限（嚴格 1,500 m²；撒水折半後等效 3,000 m²） |
| `FC-02-WARN` | `WARNING` | C 類單區達上限 `90%`（`warnRatio`）以上預警 |
| `FC-02-HIGHRISE` | `WARNING` | 11 層以上（§83）依 `occupancyGroup` + `finishGrade`（含撒水條件）超越對應上限（一般 100/200/500 m²；H-2 住宅 200/400 m²；撒水折半） |
| `FC-02-MICRO` | `INFO` | 單層 C 類微碎區劃過多（`≥ 6` 區且平均面積 `≤ 150 m²`），建議評估合理整併 |

### `FC-03` B 類垂直豎道跨層累計（§79-2）
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-03-SUM-OVER` | `BLOCKER` | 同一 `豎道群組編號` 跨層累計 `≥ 1,500 m²`（違反 `< 1,500`） |
| `FC-03-SUM-WARN` | `WARNING` | 同一 `豎道群組編號` 跨層累計達 90%（`1,350 m²`）以上預警 |
| `FC-03-ISOLATED` | `WARNING` | 僅出現於單一樓層之垂直豎道（疑似漏填 `豎道群組編號` 或他層漏畫） |
| `FC-03-NO-GROUP` | `WARNING` | B 類豎道未填寫 `豎道群組編號` |

### `FC-04` 空間用途、B-3 廚房與高火災負荷檢查（§79-1 / §86）
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-04-KITCHEN` | `WARNING` | 備註／名稱含商業廚房關鍵字卻併入大型混合區劃，提醒依 **§86 第 2 款** 單獨 1 小時區劃並設耐燃一級裝修 |
| `FC-04-HIGH-FIRE-LOAD` | `WARNING` | 變電室、受電室、發電機、儲油室、鍋爐等高火災負荷空間被包在大型區劃內，提醒單獨劃設防室 |
| `FC-04-A-MISMATCH` | `WARNING` | 辦公、住宅、客房、廁所、會議室等誤列為 A 類大空間自成區劃 |

### `FC-05` 命名編碼標準與重複檢查
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-05-NAMING` | `WARNING` | Area 名稱不符各類正規表達式編碼規則 |
| `FC-05-VERBOSE-NAME` | `INFO` | Area 名稱長度超過 `14` 字元，影響標籤清晰度 |
| `FC-05-DUP-NAME` | `BLOCKER` | 同一樓層（及棟別）內出現重複 Area 名稱 |

### `FC-06` 執照／建築樓地板面積跨方案對帳
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-06-MISSING-FLOOR` | `BLOCKER` | 參考執照面積方案有該樓層（≥ 10 m²），防火區劃方案卻漏繪（如屋突、夾層） |
| `FC-06-DRIFT` | `WARNING` | 同樓層兩方案總面積差異超過 `maxAreaDiffSqm`（20 m²）與 `maxAreaDiffPercent`（2%） |

### `FC-07` 防火門等級與遮煙性能檢討（§76 / §79-2 / §242）
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-07-DOOR-RATING` | `WARNING` | 防火門族群或實例名稱缺少明確時效／等級標示（如 `60A`、`F60A`、`F60B`） |
| `FC-07-SMOKE-DOOR` | `WARNING` | 位於昇降機／電梯／安全梯／排煙／管道間檢修門之門窗缺少「遮煙」「smoke」「60A/F60A/60B/F60B」標示 |

### `FC-08` 圖面標準、計算式對帳與出圖整潔度
| 代碼 | 嚴重度 | 說明 |
| --- | --- | --- |
| `FC-08-FORMULA-MISMATCH` | `WARNING` | 幾何分解算式淨面積與 Revit 模型 `Area.Area` 誤差超過 `areaToleranceSqm`（0.05 m²） |
| `FC-08-TEXT-ELLIPSIS` | `WARNING` | `TextNote` 含 `\u2026`（`…`）全形刪節號（應改用半形 `......`） |
| `FC-08-TEXT-DRIFT` | `WARNING` | 圖面手寫 `TextNote` 樓層總面積與實際 Area 加總誤差超過 `5.0 m²` |
| `FC-08-NO-LEGEND` | `INFO` | 尚未建立防火區劃圖例視圖 |
| `FC-08-NO-FORMULA` | `INFO` | 尚未建立「防火區劃法規與計算式檢討」視圖，或平面視圖無計算式文字註記 |
| `FC-08-VIEW-TEMPLATE` | `WARNING` | 防火區劃平面視圖未套用指定視圖樣板 |
| `FC-08-BOUNDARY-VIS` | `WARNING` | `<區域邊界>`（`OST_AreaSchemeLines`）未於平面視圖／樣板中隱藏 |
| `FC-08-COLORFILL` | `WARNING` | 平面視圖未綁定 `ColorFillScheme` |
| `FC-08-UNTAGGED` | `WARNING` | 已放置火區在平面視圖中尚無對應 `AreaTag` |
| `FC-08-TAG-OVERLAP` | `WARNING` | 相鄰兩 `AreaTag` 出圖紙面距離 `< 3.5 mm`，可能造成字樣遮擋 |
