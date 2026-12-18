import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { writeFireHtml } from './html-reporter.mjs';
import { writeXlsx } from './xlsx-writer.mjs';

export function toRegex(patternStr) {
  if (!patternStr) return null;
  let flags = '';
  let src = String(patternStr);
  if (src.startsWith('(?i)')) {
    flags = 'i';
    src = src.slice(4);
  }
  return new RegExp(src, flags);
}

export function parseFloorNumber(levelName) {
  if (!levelName) return null;
  const s = String(levelName).trim().toUpperCase();
  if (/^(R\d*F?|RF|PH\d*|ROOF|屋突|屋頂)/.test(s) || s.includes('屋突') || s.includes('屋頂')) {
    return null;
  }
  let m = s.match(/B(\d+)/);
  if (m) return -parseInt(m[1], 10);
  m = s.match(/地下(\d+)/);
  if (m) return -parseInt(m[1], 10);
  m = s.match(/^(\d+)F/);
  if (m) return parseInt(m[1], 10);
  m = s.match(/(\d+)FL?/);
  if (m) return parseInt(m[1], 10);
  m = s.match(/地上(\d+)層?/);
  if (m) return parseInt(m[1], 10);
  m = s.match(/^(\d+)層/);
  if (m) return parseInt(m[1], 10);
  return null;
}

function classifyType(rawType, rules) {
  const s = String(rawType || '').trim();
  if (!s) return { kind: 'UNKNOWN', typo: false };
  const typos = rules.typeTypoAlerts || [];
  if (typos.some((t) => s.includes(t))) return { kind: 'TYPO', typo: true };

  for (const kind of ['C', 'A', 'B']) {
    const def = rules.classDefinitions?.[kind];
    if (!def) continue;
    if (s === def.canonicalName || (def.aliases || []).some((a) => s.toLowerCase() === a.toLowerCase())) {
      return { kind, typo: false };
    }
  }
  if (s.includes('一小時') || s.includes('1小時')) return { kind: 'C', typo: false };
  if (s.includes('大空間') || s.includes('停車')) return { kind: 'A', typo: false };
  if (s.includes('垂直') || s.includes('豎道')) return { kind: 'B', typo: false };
  return { kind: 'UNKNOWN', typo: false };
}

function inferShaftFallback(areaName) {
  const s = String(areaName || '').trim();
  const m = s.match(/B[0-9]+(?:[_\-][0-9]+)?/i);
  return m ? m[0].toUpperCase() : s;
}

export function evaluateFireSnapshot(snapshot, rules) {
  const issues = [];
  const addIssue = (item) => {
    issues.push({
      code: item.code || '',
      group: item.group || '',
      severity: item.severity || 'INFO',
      codeArticle: item.codeArticle || '-',
      building: item.building || '-',
      level: item.level || '-',
      targetName: item.targetName || '-',
      message: item.message || '',
      measuredValue: item.measuredValue || '-',
      limitValue: item.limitValue || '-',
      suggestion: item.suggestion || '',
      elementIds: item.elementIds || [],
      viewId: item.viewId || 0,
      sheetId: item.sheetId || 0,
    });
  };

  const effCLimit = (rules.generalLimitSqm || 1500) * (rules.sprinklerDoublingEnabled ? (rules.sprinklerMultiplier || 2) : 1);
  const cWarnThreshold = effCLimit * (rules.warnRatio || 0.9);
  const hrCfg = rules.highRiseRules || {};
  const effHighRiseLimit = (hrCfg.limitNonCombustibleSqm || 500) * (hrCfg.sprinklerDoubling ? (rules.sprinklerMultiplier || 2) : 1);
  const shaftLimit = rules.verticalShaftMaxCumulativeSqm || 1500;
  const shaftWarn = shaftLimit * (rules.verticalShaftWarnRatio || 0.9);
  const ds = rules.drawingStandards || {};

  // FC-01 Scheme & Params
  if (!snapshot.fireSchemeFound) {
    addIssue({
      code: 'FC-01-SCHEME', group: 'FC-01', severity: 'BLOCKER', codeArticle: 'Revit 標準底盤',
      targetName: 'AreaScheme', message: '模型中找不到符合命名規則之「防火區劃面積」Area Scheme。',
      measuredValue: '0 個', limitValue: '1 個方案',
      suggestion: '請於 Revit「面積與體積計算 → 面積配置」建立「防火區劃面積」。',
    });
  }
  if (snapshot.missingSharedParams && snapshot.missingSharedParams.length > 0) {
    addIssue({
      code: 'FC-01-PARAM', group: 'FC-01', severity: 'WARNING', codeArticle: 'Revit 標準底盤',
      targetName: snapshot.missingSharedParams.join(', '),
      message: `Areas 類別尚未綁定標準共用參數：${snapshot.missingSharedParams.join('、')}。`,
      measuredValue: `缺 ${snapshot.missingSharedParams.length} 項`, limitValue: '3 項共用參數',
      suggestion: '請點選「防火區劃 底盤建置」一鍵綁定 templates/FireCompartment_SharedParams.txt。',
    });
  }
  if (snapshot.usedLegacyTypeAlias) {
    addIssue({
      code: 'FC-01-ALIAS', group: 'FC-01', severity: 'INFO', codeArticle: '參數標準化',
      targetName: '空間類型', message: '偵測到舊案參數「空間類型」，建議逐步遷移為標準共用參數「防火區劃類型」。',
      measuredValue: '舊案別名', limitValue: '防火區劃類型', suggestion: '可於明細表整併並啟用標準共用參數。',
    });
  }

  const validAreas = [];
  const floorBuckets = new Map();
  const cNameCounter = new Map();
  const cMicroBuckets = new Map();
  let cMaxAreaSqm = 0;

  for (const a of (snapshot.areas || [])) {
    const building = (a.building || '').trim() || '未分棟';
    const level = (a.level || '').trim() || '未指定樓層';
    const areaSqm = Number(a.areaSqm || 0);
    const eIds = a.elementId ? [a.elementId] : [];

    if (!a.isPlaced || areaSqm <= 0.001) {
      addIssue({
        code: 'FC-01-UNPLACED', group: 'FC-01', severity: 'BLOCKER', codeArticle: 'Revit 幾何健康',
        building, level, targetName: a.name || '(未命名)',
        message: '防火區劃 Area 未放置、未封閉或面積 <= 0 m²。',
        measuredValue: `${areaSqm.toFixed(2)} m²`, limitValue: '> 0 m²',
        suggestion: '檢查 <區域邊界> 是否閉合，並刪除多餘冗餘 Area（修改邊界記得先建新線再刪舊線）。',
        elementIds: eIds, viewId: a.viewId || 0,
      });
      continue;
    }

    const { kind, typo } = classifyType(a.compartmentType, rules);
    if (typo) {
      addIssue({
        code: 'FC-01-TYPO', group: 'FC-01', severity: 'BLOCKER', codeArticle: '§79-2 / 分類規範',
        building, level, targetName: a.name || '(未命名)',
        message: `防火區劃類型「${a.compartmentType}」含常見錯字（如「垂直束道」）。`,
        measuredValue: a.compartmentType, limitValue: '垂直豎道區劃',
        suggestion: '更正為標準名詞「垂直豎道區劃」，否則明細表與圖例配色將遺漏。',
        elementIds: eIds, viewId: a.viewId || 0,
      });
    } else if (kind === 'UNKNOWN') {
      addIssue({
        code: 'FC-01-UNKNOWN-TYPE', group: 'FC-01', severity: 'BLOCKER', codeArticle: '§79 分類規範',
        building, level, targetName: a.name || '(未命名)',
        message: `防火區劃類型空白或非標準值：「${a.compartmentType || '(空白)'}」。`,
        measuredValue: a.compartmentType || '(空白)', limitValue: 'C / A / B 三類標準值',
        suggestion: '填入「一小時防火時效」、「停車空間／大空間自成區劃」或「垂直豎道區劃」。',
        elementIds: eIds, viewId: a.viewId || 0,
      });
    }

    validAreas.push({ ...a, building, level, areaSqm, kind });

    // Floor summary bucket
    const fKey = `${building}::${level}`;
    if (!floorBuckets.has(fKey)) {
      floorBuckets.set(fKey, {
        building, level, floorNumber: parseFloorNumber(level),
        cCount: 0, cAreaSqm: 0, cMaxAreaSqm: 0,
        aCount: 0, aAreaSqm: 0, bCount: 0, bAreaSqm: 0,
        totalAreaSqm: 0, hasBlocker: false, hasWarning: false,
      });
    }
    const fb = floorBuckets.get(fKey);
    fb.totalAreaSqm += areaSqm;

    // Duplicate name check per building + level
    const nameKey = `${fKey}::${(a.name || '').trim()}`;
    if ((a.name || '').trim()) {
      cNameCounter.set(nameKey, [...(cNameCounter.get(nameKey) || []), a]);
    }

    // Verbose name check
    const maxLen = ds.maxAreaNameLength || 14;
    if ((a.name || '').length > maxLen) {
      addIssue({
        code: 'FC-05-VERBOSE-NAME', group: 'FC-05', severity: 'INFO', codeArticle: '製圖整潔規範',
        building, level, targetName: a.name,
        message: `區劃名稱長度 (${a.name.length} 字) 超過 ${maxLen} 字，易導致平面標籤重疊。`,
        measuredValue: `${a.name.length} 字`, limitValue: `<= ${maxLen} 字`,
        suggestion: '簡碼保留於 Name（例如 1C1），空間用途移入 Comments（備註）。',
        elementIds: eIds, viewId: a.viewId || 0,
      });
    }

    if (kind === 'C') {
      fb.cCount += 1;
      fb.cAreaSqm += areaSqm;
      if (areaSqm > fb.cMaxAreaSqm) fb.cMaxAreaSqm = areaSqm;
      if (areaSqm > cMaxAreaSqm) cMaxAreaSqm = areaSqm;

      if (areaSqm > effCLimit) {
        fb.hasBlocker = true;
        addIssue({
          code: 'FC-02-OVER', group: 'FC-02', severity: 'BLOCKER', codeArticle: '建築技術規則 §79',
          building, level, targetName: a.name,
          message: `C 類一般防火區劃面積 ${areaSqm.toFixed(2)} m² 超過上限 ${effCLimit.toFixed(0)} m²。`,
          measuredValue: `${areaSqm.toFixed(2)} m²`, limitValue: `<= ${effCLimit.toFixed(0)} m²`,
          suggestion: '沿實際 1hr 防火牆及 60A/60B 防火門或防火捲門切割為兩個以上 C 類區劃。',
          elementIds: eIds, viewId: a.viewId || 0,
        });
      } else if (areaSqm >= cWarnThreshold) {
        fb.hasWarning = true;
        addIssue({
          code: 'FC-02-WARN', group: 'FC-02', severity: 'WARNING', codeArticle: '建築技術規則 §79',
          building, level, targetName: a.name,
          message: `C 類面積 ${areaSqm.toFixed(2)} m² 已達上限 90%（${cWarnThreshold.toFixed(0)} m²）預警線。`,
          measuredValue: `${areaSqm.toFixed(2)} m²`, limitValue: `< ${cWarnThreshold.toFixed(0)} m² (90%)`,
          suggestion: '複核後續設計變更是否可能突破 1,500 / 3,000 m² 上限。',
          elementIds: eIds, viewId: a.viewId || 0,
        });
      }

      if (hrCfg.enabled && fb.floorNumber !== null && fb.floorNumber >= (hrCfg.floorThreshold || 11) && areaSqm > effHighRiseLimit) {
        fb.hasWarning = true;
        addIssue({
          code: 'FC-02-HIGHRISE', group: 'FC-02', severity: 'WARNING', codeArticle: '建築技術規則 §79第2項 / §242',
          building, level, targetName: a.name,
          message: `${level} 為 ${hrCfg.floorThreshold || 11}F 以上樓層，單區面積 ${areaSqm.toFixed(2)} m² 超過耐燃一級檢討門檻 ${effHighRiseLimit.toFixed(0)} m²。`,
          measuredValue: `${areaSqm.toFixed(2)} m²`, limitValue: `<= ${effHighRiseLimit.toFixed(0)} m² (11F+)`,
          suggestion: '確認該層室內裝修材料等級、撒水加倍條件或高層免區劃依據。',
          elementIds: eIds, viewId: a.viewId || 0,
        });
      }

      const mb = cMicroBuckets.get(fKey) || { count: 0, total: 0, ids: [], viewId: a.viewId || 0, building, level };
      mb.count += 1; mb.total += areaSqm; if (a.elementId) mb.ids.push(a.elementId);
      cMicroBuckets.set(fKey, mb);

      if (areaSqm > (ds.highFireLoadContainerThresholdSqm || 300)) {
        const hay = `${a.name || ''} ${a.comments || ''}`;
        const hitKw = (rules.highFireLoadKeywords || []).find((k) => hay.includes(k));
        if (hitKw) {
          fb.hasWarning = true;
          addIssue({
            code: 'FC-04-HIGH-FIRE-LOAD', group: 'FC-04', severity: 'WARNING', codeArticle: '建築技術規則 §79 / §79-3',
            building, level, targetName: a.name,
            message: `大面積 C 類區劃（${areaSqm.toFixed(2)} m²）備註包含高火災負荷關鍵字「${hitKw}」。`,
            measuredValue: hitKw, limitValue: '高火載機房宜獨立區劃',
            suggestion: '確認變電、發電機、儲油、廚房或垃圾室是否已以 1hr 防火牆及 60A/60B 防火門獨立分區。',
            elementIds: eIds, viewId: a.viewId || 0,
          });
        }
      }
    } else if (kind === 'A') {
      fb.aCount += 1;
      fb.aAreaSqm += areaSqm;
      const hay = `${a.name || ''} ${a.comments || ''}`.toLowerCase();
      const hasValid = (rules.largeSpaceValidKeywords || []).some((k) => hay.includes(k.toLowerCase()));
      const hasSuspicious = (rules.nonLargeSpaceSuspiciousKeywords || []).some((k) => hay.includes(k.toLowerCase()));
      if (hasSuspicious && !hasValid) {
        fb.hasWarning = true;
        addIssue({
          code: 'FC-04-A-MISMATCH', group: 'FC-04', severity: 'WARNING', codeArticle: '建築技術規則 §79-1',
          building, level, targetName: a.name,
          message: `歸類為 A 類（§79-1 免面積限制大空間），但描述「${a.comments || a.name}」疑似一般居室用途。`,
          measuredValue: a.comments || a.name, limitValue: '停車／廠房／場館／大空間',
          suggestion: '一般辦公／客房／走廊不適用 §79-1，請確認是否應改列 C 類。',
          elementIds: eIds, viewId: a.viewId || 0,
        });
      }
    } else if (kind === 'B') {
      fb.bCount += 1;
      fb.bAreaSqm += areaSqm;
      if (!(a.shaftGroup || '').trim()) {
        fb.hasWarning = true;
        addIssue({
          code: 'FC-03-NO-GROUP', group: 'FC-03', severity: 'WARNING', codeArticle: '建築技術規則 §79-2',
          building, level, targetName: a.name,
          message: 'B 類垂直豎道未填寫「豎道群組編號」，系統改依名稱猜測跨層分組。',
          measuredValue: '(空白)', limitValue: '必填豎道群組編號',
          suggestion: '請於各層同支豎道填入相同「豎道群組編號」（連通雙梯井填如 B22_23）。',
          elementIds: eIds, viewId: a.viewId || 0,
        });
      }
    }

    if (kind === 'C' || kind === 'A' || kind === 'B') {
      const rx = toRegex(rules.classDefinitions?.[kind]?.namingPattern);
      if (rx && a.name && !rx.test(a.name.trim())) {
        addIssue({
          code: 'FC-05-NAMING', group: 'FC-05', severity: 'WARNING', codeArticle: '製圖編碼標準',
          building, level, targetName: a.name,
          message: `${kind} 類區劃名稱「${a.name}」不符標準編碼樣式。`,
          measuredValue: a.name, limitValue: rules.classDefinitions[kind].namingPattern,
          suggestion: `建議採用標準簡碼（例：${kind === 'C' ? '1C1' : (kind === 'A' ? 'B2A' : '3B1')}）。`,
          elementIds: eIds, viewId: a.viewId || 0,
        });
      }
    }
  }

  for (const [, list] of cNameCounter.entries()) {
    if (list.length > 1) {
      addIssue({
        code: 'FC-05-DUP-NAME', group: 'FC-05', severity: 'BLOCKER', codeArticle: '製圖編碼標準',
        building: list[0].building || '未分棟', level: list[0].level || '-', targetName: list[0].name,
        message: `同棟同層出現 ${list.length} 個重複名稱「${list[0].name}」之防火區劃 Area。`,
        measuredValue: `${list.length} 筆重複`, limitValue: '唯一名稱',
        suggestion: '依順序重新編號並核對明細表。',
        elementIds: list.map((x) => x.elementId).filter(Boolean), viewId: list[0].viewId || 0,
      });
    }
  }

  if (ds.checkMicroFragmentation !== false) {
    for (const [, mb] of cMicroBuckets.entries()) {
      const avg = mb.count > 0 ? mb.total / mb.count : 0;
      if (mb.count >= (ds.microFragmentMinCount || 6) && avg < (ds.microFragmentMaxAvgAreaSqm || 150)) {
        addIssue({
          code: 'FC-02-MICRO', group: 'FC-02', severity: 'INFO', codeArticle: '製圖整併原則',
          building: mb.building, level: mb.level, targetName: `${mb.level} C類共 ${mb.count} 區`,
          message: `同層切分多達 ${mb.count} 個小型 C 類（平均 ${avg.toFixed(1)} m²），請確認是否誤把房間表直接當防火區劃。`,
          measuredValue: `均 ${avg.toFixed(1)} m²`, limitValue: '無實體防火牆應整併',
          suggestion: '相鄰空間無 1hr 防火牆＋60A/60B 門或防火捲門阻隔者，請合併為單一 C 類區劃。',
          elementIds: mb.ids, viewId: mb.viewId,
        });
      }
    }
  }

  // FC-03 B-class cumulative summation
  const shaftBuckets = new Map();
  for (const a of validAreas.filter((x) => x.kind === 'B')) {
    const grp = (a.shaftGroup || '').trim() || inferShaftFallback(a.name);
    const key = `${a.building}::${grp}`;
    if (!shaftBuckets.has(key)) {
      shaftBuckets.set(key, { building: a.building, shaftGroup: grp, levels: new Set(), sum: 0, ids: [], viewId: a.viewId || 0 });
    }
    const sb = shaftBuckets.get(key);
    sb.levels.add(a.level);
    sb.sum += a.areaSqm;
    if (a.elementId) sb.ids.push(a.elementId);
  }

  const shaftSummaries = [];
  let bMaxCumulativeSqm = 0;
  for (const [, sb] of shaftBuckets.entries()) {
    const levelCount = sb.levels.size;
    const isIso = (rules.flagSingleFloorIsolatedShaft !== false) && levelCount === 1;
    let status = 'PASS';
    if (sb.sum >= shaftLimit) {
      status = 'BLOCKER';
      addIssue({
        code: 'FC-03-SUM-OVER', group: 'FC-03', severity: 'BLOCKER', codeArticle: '建築技術規則 §79-2',
        building: sb.building, level: [...sb.levels].join(', '), targetName: sb.shaftGroup,
        message: `垂直豎道群組「${sb.shaftGroup}」跨 ${levelCount} 層累計面積 ${sb.sum.toFixed(2)} m² 違反 < ${shaftLimit.toFixed(0)} m² 上限。`,
        measuredValue: `${sb.sum.toFixed(2)} m²`, limitValue: `< ${shaftLimit.toFixed(0)} m²`,
        suggestion: '依 §79-2 檢討分段防火樓板區劃或確認井道面積界線。',
        elementIds: sb.ids, viewId: sb.viewId,
      });
    } else if (sb.sum >= shaftWarn) {
      status = 'WARNING';
      addIssue({
        code: 'FC-03-SUM-WARN', group: 'FC-03', severity: 'WARNING', codeArticle: '建築技術規則 §79-2',
        building: sb.building, level: [...sb.levels].join(', '), targetName: sb.shaftGroup,
        message: `垂直豎道群組「${sb.shaftGroup}」累計 ${sb.sum.toFixed(2)} m² 已達 90% 預警。`,
        measuredValue: `${sb.sum.toFixed(2)} m²`, limitValue: `< ${shaftLimit.toFixed(0)} m²`,
        suggestion: '確認同組所有貫穿樓層與連通井道是否均已計入。',
        elementIds: sb.ids, viewId: sb.viewId,
      });
    }
    if (isIso) {
      if (status === 'PASS') status = 'WARNING';
      addIssue({
        code: 'FC-03-ISOLATED', group: 'FC-03', severity: 'WARNING', codeArticle: '建築技術規則 §79-2',
        building: sb.building, level: [...sb.levels].join(', '), targetName: sb.shaftGroup,
        message: `B 類豎道「${sb.shaftGroup}」僅存在於單一樓層（${[...sb.levels].join(', ')}），疑似單層獨立空間誤分類。`,
        measuredValue: '1 層', limitValue: '>= 2 層貫穿豎道',
        suggestion: '若未垂直貫穿多層（如屋頂局部前室），應改列 C 類「一小時防火時效」。',
        elementIds: sb.ids, viewId: sb.viewId,
      });
    }
    if (sb.sum > bMaxCumulativeSqm) bMaxCumulativeSqm = sb.sum;
    shaftSummaries.push({
      building: sb.building,
      shaftGroup: sb.shaftGroup,
      levelCount,
      levelsText: [...sb.levels].join(', '),
      cumulativeAreaSqm: Number(sb.sum.toFixed(2)),
      limitSqm: shaftLimit,
      utilizationPct: Number(((sb.sum / shaftLimit) * 100).toFixed(1)),
      isIsolatedSingleFloor: isIso,
      status,
      elementIds: sb.ids,
      sampleViewId: sb.viewId,
    });
  }

  // FC-06 Reconciliation against reference AreaScheme
  const reconciliations = [];
  const recCfg = rules.reconciliation || {};
  if (recCfg.enabled !== false && snapshot.referenceSchemeFound) {
    const fireByLevel = new Map();
    for (const a of validAreas) {
      fireByLevel.set(a.level, (fireByLevel.get(a.level) || 0) + a.areaSqm);
    }
    const allLevels = new Set([...fireByLevel.keys(), ...Object.keys(snapshot.referenceFloorTotalsSqm || {})]);
    for (const lvl of allLevels) {
      const fSqm = fireByLevel.get(lvl) || 0;
      const rSqm = Number((snapshot.referenceFloorTotalsSqm || {})[lvl] || 0);
      const diff = fSqm - rSqm;
      const absDiff = Math.abs(diff);
      const pct = rSqm > 0.01 ? (absDiff / rSqm) * 100 : (fSqm > 0.01 ? 100 : 0);
      let status = 'PASS';
      let notes = '面積與執照參考方案吻合';

      if (recCfg.checkMissingFloors !== false && rSqm > (recCfg.minRefFloorAreaSqm || 10) && fSqm <= 0.01) {
        status = 'BLOCKER';
        notes = '執照參考方案有面積，但防火區劃方案漏繪該樓層（常見於屋突／頂層）';
        addIssue({
          code: 'FC-06-MISSING-FLOOR', group: 'FC-06', severity: 'BLOCKER', codeArticle: '跨方案完整度',
          building: '-', level: lvl, targetName: lvl,
          message: `樓層「${lvl}」於參考面積方案共有 ${rSqm.toFixed(2)} m²，但防火區劃方案面積為 0 m²（漏層）。`,
          measuredValue: '0 m²', limitValue: `約 ${rSqm.toFixed(2)} m²`,
          suggestion: `補建 ${lvl} 防火區劃平面視圖與 Area（勿漏屋突／頂層）。`,
        });
      } else if (absDiff > (recCfg.maxAreaDiffSqm || 20) && pct > (recCfg.maxAreaDiffPercent || 2)) {
        status = 'WARNING';
        notes = '差異大於容許值，請確認底圖版次更新或陽台／戶外梯／挑空扣除差異';
        addIssue({
          code: 'FC-06-DRIFT', group: 'FC-06', severity: 'WARNING', codeArticle: '跨方案面積對帳',
          building: '-', level: lvl, targetName: lvl,
          message: `樓層「${lvl}」火區總面積 (${fSqm.toFixed(2)} m²) 與參考方案 (${rSqm.toFixed(2)} m²) 差 ${diff.toFixed(2)} m² (${pct.toFixed(1)}%)。`,
          measuredValue: `${fSqm.toFixed(2)} m²`, limitValue: `${rSqm.toFixed(2)} m² (±${recCfg.maxAreaDiffSqm || 20} m² / ±${recCfg.maxAreaDiffPercent || 2}%)`,
          suggestion: '逐區比對最新建照底圖與外牆外皮／陽台／戶外梯扣除邊界。',
        });
      }
      reconciliations.push({
        level: lvl,
        fireAreaSqm: Number(fSqm.toFixed(2)),
        referenceAreaSqm: Number(rSqm.toFixed(2)),
        diffSqm: Number(diff.toFixed(2)),
        diffPercent: Number(pct.toFixed(2)),
        status,
        notes,
      });
    }
  }

  // FC-07 Fire Doors
  if (rules.fireDoorCheck?.enabled && Array.isArray(snapshot.fireDoorsMissingRating) && snapshot.fireDoorsMissingRating.length > 0) {
    const missingCount = snapshot.fireDoorsMissingRating.length;
    addIssue({
      code: 'FC-07-DOOR-RATING', group: 'FC-07', severity: 'WARNING', codeArticle: '建築技術規則 §76',
      targetName: `防火門窗共 ${missingCount} 樘`,
      message: `偵測到 ${missingCount} 樘類型名稱含防火／60A／60B／遮煙字樣之門窗，其「Fire Rating」參數空白。`,
      measuredValue: `${missingCount} 樘缺值`, limitValue: 'Fire Rating 必填',
      suggestion: '補齊門窗類型之防火時效參數（如 F60A / F60B）。',
      elementIds: snapshot.fireDoorsMissingRating.slice(0, 20),
    });
  }

  // FC-08 Drawing standards, TextNote ellipsis & sync
  for (const tn of (snapshot.textNotes || [])) {
    const txt = String(tn.text || '');
    if (ds.forbidUnicodeEllipsis !== false && txt.includes('\u2026')) {
      addIssue({
        code: 'FC-08-TEXT-ELLIPSIS', group: 'FC-08', severity: 'WARNING', codeArticle: '字型相容規範',
        level: tn.level || '-', targetName: 'TextNote',
        message: '平面文字註解包含全形刪節號「…」，於部分 CAD／Revit 字型會列印為「?」亂碼。',
        measuredValue: txt.slice(0, 40), limitValue: '半形 ......OK!',
        suggestion: '替換為半形點號「......OK!」。',
        elementIds: tn.elementId ? [tn.elementId] : [], viewId: tn.viewId || 0,
      });
    }
    if (ds.checkTextNoteAreaSync !== false && tn.statedAreaSqm > 0 && tn.expectedFloorAreaSqm > 0) {
      const diff = Math.abs(tn.statedAreaSqm - tn.expectedFloorAreaSqm);
      if (diff > (ds.textNoteSyncToleranceSqm || 5.0)) {
        addIssue({
          code: 'FC-08-TEXT-DRIFT', group: 'FC-08', severity: 'WARNING', codeArticle: '圖表一致性',
          level: tn.level || '-', targetName: '手打面積註解',
          message: `手打文字面積 (${tn.statedAreaSqm.toFixed(2)} m²) 與模型明細表總面積 (${tn.expectedFloorAreaSqm.toFixed(2)} m²) 誤差達 ${diff.toFixed(2)} m²。`,
          measuredValue: `${tn.statedAreaSqm.toFixed(2)} m²`, limitValue: `${tn.expectedFloorAreaSqm.toFixed(2)} m²`,
          suggestion: '更新文字註解與最新面積明細表同步，避免設計圖數字互相矛盾。',
          elementIds: tn.elementId ? [tn.elementId] : [], viewId: tn.viewId || 0,
        });
      }
    }
  }

  if (snapshot.missingPureLegendView) {
    addIssue({
      code: 'FC-08-NO-LEGEND', group: 'FC-08', severity: 'INFO', codeArticle: '圖面圖例規範',
      targetName: '防火區劃圖 標示', message: '模型尚未建立名稱含「防火區劃」之純 Revit 圖例（Legend）視圖。',
      measuredValue: '0 個 Legend', limitValue: '1 個純 Legend 視圖',
      suggestion: '建立含 3 類 2:1 矩形色塊之 Legend 視圖，勿以裁切平面視圖替代。',
    });
  }

  for (const vp of (snapshot.areaPlanViews || [])) {
    if (!vp.hasViewTemplate) {
      addIssue({
        code: 'FC-08-VIEW-TEMPLATE', group: 'FC-08', severity: 'WARNING', codeArticle: '視圖樣板規範',
        level: vp.level || '-', targetName: vp.viewName,
        message: `防火區劃平面視圖「${vp.viewName}」未套用視圖樣板。`,
        measuredValue: '無樣板', limitValue: '防火區劃面積圖',
        suggestion: '套用標準視圖樣板（隱藏線 HLR、粗略、出圖隱藏區域邊界）。', viewId: vp.viewId || 0,
      });
    }
    if (vp.isPlacedOnSheet && vp.areaBoundaryLinesVisible) {
      addIssue({
        code: 'FC-08-BOUNDARY-VIS', group: 'FC-08', severity: 'WARNING', codeArticle: '出圖整潔規範',
        level: vp.level || '-', targetName: vp.viewName,
        message: `已配置於圖紙之正式火區平面視圖「${vp.viewName}」仍顯示 <區域邊界> 線。`,
        measuredValue: '邊界線可見', limitValue: '正式圖紙隱藏邊界線',
        suggestion: '於視圖樣板隱藏 <區域邊界>（OST_AreaSchemeLines），保留乾淨灰階色塊輪廓。',
        viewId: vp.viewId || 0, sheetId: vp.sheetId || 0,
      });
    }
    if (vp.untaggedAreaCount > 0) {
      addIssue({
        code: 'FC-08-UNTAGGED', group: 'FC-08', severity: 'WARNING', codeArticle: '標籤完整度',
        level: vp.level || '-', targetName: vp.viewName,
        message: `視圖「${vp.viewName}」尚有 ${vp.untaggedAreaCount} 個有效防火區劃未放置 AreaTag 標籤。`,
        measuredValue: `漏標 ${vp.untaggedAreaCount} 區`, limitValue: '全區皆須標記',
        suggestion: '補放置僅顯示 Name 之防火區劃標籤。', viewId: vp.viewId || 0,
      });
    }
    if (vp.overlappingTagCount > 0) {
      addIssue({
        code: 'FC-08-TAG-OVERLAP', group: 'FC-08', severity: 'WARNING', codeArticle: '圖面可讀性',
        level: vp.level || '-', targetName: vp.viewName,
        message: `視圖「${vp.viewName}」偵測到 ${vp.overlappingTagCount} 組核心區 AreaTag 座標過近相互重疊。`,
        measuredValue: `${vp.overlappingTagCount} 組重疊`, limitValue: '0 組重疊',
        suggestion: '於梯間／電梯核心區拉開重疊標籤或僅保留精簡 Name。', viewId: vp.viewId || 0,
      });
    }
  }

  const floorSummaries = [...floorBuckets.values()].map((fb) => ({
    building: fb.building,
    level: fb.level,
    floorNumber: fb.floorNumber,
    cCount: fb.cCount,
    cAreaSqm: Number(fb.cAreaSqm.toFixed(2)),
    cMaxAreaSqm: Number(fb.cMaxAreaSqm.toFixed(2)),
    aCount: fb.aCount,
    aAreaSqm: Number(fb.aAreaSqm.toFixed(2)),
    bCount: fb.bCount,
    bAreaSqm: Number(fb.bAreaSqm.toFixed(2)),
    totalAreaSqm: Number(fb.totalAreaSqm.toFixed(2)),
    status: fb.hasBlocker ? 'BLOCKER' : (fb.hasWarning ? 'WARNING' : 'PASS'),
  }));

  const blockerCount = issues.filter((i) => i.severity === 'BLOCKER').length;
  const warningCount = issues.filter((i) => i.severity === 'WARNING').length;
  const infoCount = issues.filter((i) => i.severity === 'INFO').length;

  return {
    meta: {
      documentTitle: snapshot.documentTitle || 'RevitProject',
      profileName: rules.profileName || '-',
      fireSchemeName: snapshot.fireSchemeName || '-',
      referenceSchemeName: snapshot.referenceSchemeName || '',
      generatedAt: new Date().toISOString().replace('T', ' ').slice(0, 19),
    },
    summary: {
      totalAreaCount: validAreas.length,
      totalFireAreaSqm: Number(validAreas.reduce((s, a) => s + a.areaSqm, 0).toFixed(2)),
      cMaxAreaSqm: Number(cMaxAreaSqm.toFixed(2)),
      effectiveCLimitSqm: effCLimit,
      bMaxCumulativeSqm: Number(bMaxCumulativeSqm.toFixed(2)),
      verticalShaftLimitSqm: shaftLimit,
      blockerCount,
      warningCount,
      infoCount,
    },
    issues,
    floorSummaries,
    shaftSummaries,
    reconciliations,
  };
}

export function exportFireReports(result, outDir) {
  fs.mkdirSync(outDir, { recursive: true });
  const htmlPath = path.join(outDir, 'fire-qa-report.html');
  const xlsxPath = path.join(outDir, 'fire-qa-signoff.xlsx');
  writeFireHtml(result, htmlPath);
  writeXlsx(xlsxPath, [
    {
      name: '總覽摘要',
      columns: [{ header: '項目', width: 28 }, { header: '數值', width: 32 }, { header: '說明', width: 50 }],
      rows: [
        ['專案名稱', result.meta.documentTitle, '目前開啟模型'],
        ['規則基準', result.meta.profileName, 'JSON 規則設定檔'],
        ['有效火區總數', result.summary.totalAreaCount, '有效封閉之防火區劃 Areas'],
        ['火區總面積 (m²)', result.summary.totalFireAreaSqm, 'A+B+C 合計'],
        ['C類最大單區 (m²)', result.summary.cMaxAreaSqm, `上限 ${result.summary.effectiveCLimitSqm} m²`],
        ['B類豎道最大累計 (m²)', result.summary.bMaxCumulativeSqm, `上限 < ${result.summary.verticalShaftLimitSqm} m²`],
        ['BLOCKER 數', result.summary.blockerCount, '須全數清零始得發圖'],
        ['WARNING 數', result.summary.warningCount, '須設計複核簽認'],
        ['INFO 數', result.summary.infoCount, '製圖品質優化提醒'],
      ],
    },
    {
      name: '待修正簽核清單',
      rowSeverityColIndex: 2,
      columns: [
        { header: '規則碼', width: 18 }, { header: '群組', width: 10 }, { header: '等級', width: 12 },
        { header: '法規依據', width: 24 }, { header: '棟別', width: 14 }, { header: '樓層', width: 12 },
        { header: '目標對象', width: 20 }, { header: '實測值', width: 18 }, { header: '基準值', width: 20 },
        { header: '問題說明', width: 46 }, { header: '建議處置', width: 42 }, { header: '責任人 / 覆核狀態', width: 18 },
      ],
      rows: result.issues.map((i) => [
        i.code, i.group, i.severity, i.codeArticle, i.building, i.level,
        i.targetName, i.measuredValue, i.limitValue, i.message, i.suggestion, '待處理',
      ]),
    },
    {
      name: '分棟分層面積總表',
      rowSeverityColIndex: 7,
      columns: [
        { header: '棟別', width: 16 }, { header: '樓層', width: 12 }, { header: 'C類數', width: 10 },
        { header: 'C類面積(m²)', width: 14 }, { header: 'C類最大(m²)', width: 14 },
        { header: 'A類面積(m²)', width: 14 }, { header: 'B類面積(m²)', width: 14 }, { header: '狀態', width: 12 },
      ],
      rows: result.floorSummaries.map((f) => [f.building, f.level, f.cCount, f.cAreaSqm, f.cMaxAreaSqm, f.aAreaSqm, f.bAreaSqm, f.status]),
    },
    {
      name: '垂直豎道跨層累計',
      rowSeverityColIndex: 6,
      columns: [
        { header: '棟別', width: 16 }, { header: '豎道群組編號', width: 18 }, { header: '層數', width: 10 },
        { header: '涵蓋樓層', width: 28 }, { header: '累計面積(m²)', width: 15 }, { header: '法規上限(m²)', width: 15 },
        { header: '狀態', width: 12 },
      ],
      rows: result.shaftSummaries.map((s) => [s.building, s.shaftGroup, s.levelCount, s.levelsText, s.cumulativeAreaSqm, s.limitSqm, s.status]),
    },
    {
      name: '執照面積對帳表',
      rowSeverityColIndex: 5,
      columns: [
        { header: '樓層', width: 14 }, { header: '火區面積(m²)', width: 15 }, { header: '參考面積(m²)', width: 15 },
        { header: '面積差(m²)', width: 14 }, { header: '偏差率(%)', width: 12 }, { header: '狀態', width: 12 }, { header: '說明', width: 42 },
      ],
      rows: result.reconciliations.map((r) => [r.level, r.fireAreaSqm, r.referenceAreaSqm, r.diffSqm, r.diffPercent, r.status, r.notes]),
    },
  ]);
  return { htmlPath, xlsxPath };
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  const [, , snapPath, rulePath, outDirArg] = process.argv;
  if (!snapPath || !rulePath) {
    console.error('用法: node fire-audit-engine.mjs <snapshot.json> <rules.json> [outDir]');
    process.exit(1);
  }
  const snap = JSON.parse(fs.readFileSync(path.resolve(snapPath), 'utf8').replace(/^\uFEFF/, ''));
  const rules = JSON.parse(fs.readFileSync(path.resolve(rulePath), 'utf8').replace(/^\uFEFF/, ''));
  const res = evaluateFireSnapshot(snap, rules);
  const { htmlPath, xlsxPath } = exportFireReports(res, path.resolve(outDirArg || 'fire-qa-out'));
  console.log(`完成: B=${res.summary.blockerCount}, W=${res.summary.warningCount}, I=${res.summary.infoCount}`);
  console.log(`HTML: ${htmlPath}`);
  console.log(`XLSX: ${xlsxPath}`);
}
