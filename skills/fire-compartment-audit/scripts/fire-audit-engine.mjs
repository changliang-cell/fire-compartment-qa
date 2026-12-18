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

export function roundHalfUp(value, decimals = 2) {
  const dec = Math.max(0, Math.min(6, Number(decimals ?? 2)));
  const factor = Math.pow(10, dec);
  const sign = value < 0 ? -1 : 1;
  return sign * Math.round(Math.abs(value) * factor + 1e-12) / factor;
}

function fmt(value, decimals = 2) {
  return Number(value).toFixed(Math.max(0, Math.min(6, Number(decimals ?? 2))));
}

function fmtComma(value, decimals = 2) {
  const dec = Math.max(0, Math.min(6, Number(decimals ?? 2)));
  return Number(value).toLocaleString('en-US', { minimumFractionDigits: dec, maximumFractionDigits: dec });
}

function dist(a, b) {
  return Math.hypot(a[0] - b[0], a[1] - b[1]);
}

function naturalKey(s) {
  return String(s || '').replace(/\d+/g, (m) => m.padStart(6, '0'));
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

function floorSortRank(levelName, floorNum) {
  if (floorNum !== null && floorNum !== undefined) return floorNum;
  const s = String(levelName || '').trim().toUpperCase();
  if (s.startsWith('R') || s.includes('屋') || s.startsWith('PH')) return 9000;
  return 8000;
}

export function simplifyPolygon(points, dupTolMm = 1.0, collinearTolMm = 1.0) {
  const cleaned = [];
  for (const p of (points || [])) {
    if (!Array.isArray(p) || p.length < 2) continue;
    if (cleaned.length === 0 || dist(cleaned[cleaned.length - 1], p) > dupTolMm) {
      cleaned.push([p[0], p[1]]);
    }
  }
  while (cleaned.length > 1 && dist(cleaned[0], cleaned[cleaned.length - 1]) <= dupTolMm) {
    cleaned.pop();
  }
  if (cleaned.length < 3) return cleaned;

  let removed = true;
  while (removed && cleaned.length > 3) {
    removed = false;
    for (let i = 0; i < cleaned.length; i += 1) {
      const prev = cleaned[(i - 1 + cleaned.length) % cleaned.length];
      const cur = cleaned[i];
      const next = cleaned[(i + 1) % cleaned.length];
      const baseLen = dist(prev, next);
      if (baseLen <= dupTolMm) {
        cleaned.splice(i, 1);
        removed = true;
        break;
      }
      const cross = Math.abs((next[0] - prev[0]) * (cur[1] - prev[1]) - (next[1] - prev[1]) * (cur[0] - prev[0]));
      if (cross / baseLen <= collinearTolMm) {
        cleaned.splice(i, 1);
        removed = true;
        break;
      }
    }
  }
  return cleaned;
}

export function polygonAreaSqm(points) {
  if (!points || points.length < 3) return 0;
  let sum = 0;
  for (let i = 0; i < points.length; i += 1) {
    const a = points[i];
    const b = points[(i + 1) % points.length];
    sum += a[0] * b[1] - b[0] * a[1];
  }
  return Math.abs(sum) / 2.0 / 1000000.0;
}

export function selectOuterLoopIndex(loopPointSets) {
  let best = 0;
  let bestArea = -Infinity;
  for (let i = 0; i < (loopPointSets || []).length; i += 1) {
    const area = Math.abs(polygonAreaSqm(loopPointSets[i]));
    if (area > bestArea) {
      bestArea = area;
      best = i;
    }
  }
  return best;
}

function interiorAngleDeg(prev, cur, next) {
  const ux = prev[0] - cur[0];
  const uy = prev[1] - cur[1];
  const vx = next[0] - cur[0];
  const vy = next[1] - cur[1];
  const lu = Math.hypot(ux, uy);
  const lv = Math.hypot(vx, vy);
  if (lu <= 1e-9 || lv <= 1e-9) return 0;
  const cos = Math.max(-1, Math.min(1, (ux * vx + uy * vy) / (lu * lv)));
  return Math.acos(cos) * 180 / Math.PI;
}

function areSegmentsParallel(a0, a1, b0, b1, tolDeg) {
  const ax = a1[0] - a0[0], ay = a1[1] - a0[1];
  const bx = b1[0] - b0[0], by = b1[1] - b0[1];
  const la = Math.hypot(ax, ay), lb = Math.hypot(bx, by);
  if (la <= 1e-6 || lb <= 1e-6) return false;
  const cos = Math.min(1, Math.abs((ax * bx + ay * by) / (la * lb)));
  return Math.acos(cos) * 180 / Math.PI <= tolDeg;
}

function clusterSorted(vals, tol) {
  const sorted = [...vals].sort((a, b) => a - b);
  const out = [];
  for (const v of sorted) {
    if (out.length === 0 || Math.abs(v - out[out.length - 1]) > tol) out.push(v);
  }
  return out;
}

function snapCoord(v, clusters, tol) {
  for (const c of clusters) {
    if (Math.abs(v - c) <= tol) return c;
  }
  return v;
}

function sameIntervals(a, b) {
  if (a.length !== b.length) return false;
  for (let i = 0; i < a.length; i += 1) {
    if (Math.abs(a[i][0] - b[i][0]) > 2.0 || Math.abs(a[i][1] - b[i][1]) > 2.0) return false;
  }
  return true;
}

function sweepStrips(rot, axisCoords, xSweep) {
  const n = rot.length;
  const strips = [];
  for (let s = 0; s < axisCoords.length - 1; s += 1) {
    const c0 = axisCoords[s], c1 = axisCoords[s + 1];
    if (c1 - c0 <= 1.0) continue;
    const mid = (c0 + c1) / 2.0;
    const crossings = [];
    for (let i = 0; i < n; i += 1) {
      const a = rot[i], b = rot[(i + 1) % n];
      const ac = xSweep ? a[0] : a[1], bc = xSweep ? b[0] : b[1];
      const ao = xSweep ? a[1] : a[0], bo = xSweep ? b[1] : b[0];
      if (Math.abs(ao - bo) <= 2.0) {
        if (Math.min(ac, bc) < mid && Math.max(ac, bc) > mid) crossings.push((ao + bo) / 2.0);
      }
    }
    crossings.sort((u, v) => u - v);
    if (crossings.length === 0 || crossings.length % 2 !== 0) return null;
    const intervals = [];
    for (let k = 0; k < crossings.length; k += 2) {
      if (crossings[k + 1] - crossings[k] > 1.0) intervals.push([crossings[k], crossings[k + 1]]);
    }
    if (strips.length > 0 && Math.abs(strips[strips.length - 1].c1 - c0) <= 2.0 && sameIntervals(strips[strips.length - 1].intervals, intervals)) {
      strips[strips.length - 1].c1 = c1;
    } else {
      strips.push({ c0, c1, intervals });
    }
  }
  const rects = [];
  for (const st of strips) {
    const wMm = st.c1 - st.c0;
    for (const iv of st.intervals) rects.push({ wMm, hMm: iv[1] - iv[0] });
  }
  return rects;
}

function tryDecomposeOrthogonal(pts, angleTol) {
  if (!pts || pts.length < 6 || pts.length % 2 !== 0) return null;
  const n = pts.length;
  for (let i = 0; i < n; i += 1) {
    if (Math.abs(interiorAngleDeg(pts[(i - 1 + n) % n], pts[i], pts[(i + 1) % n]) - 90) > angleTol) return null;
  }
  let bestIdx = 0, bestLen = -1;
  for (let i = 0; i < n; i += 1) {
    const d = dist(pts[i], pts[(i + 1) % n]);
    if (d > bestLen) { bestLen = d; bestIdx = i; }
  }
  const origin = pts[0];
  const pA = pts[bestIdx], pB = pts[(bestIdx + 1) % n];
  const theta = Math.atan2(pB[1] - pA[1], pB[0] - pA[0]);
  const cosT = Math.cos(-theta), sinT = Math.sin(-theta);
  const rot = pts.map((p) => {
    const dx = p[0] - origin[0], dy = p[1] - origin[1];
    return [dx * cosT - dy * sinT, dx * sinT + dy * cosT];
  });
  const xs = clusterSorted(rot.map((p) => p[0]), 2.0);
  const ys = clusterSorted(rot.map((p) => p[1]), 2.0);
  if (xs.length < 2 || ys.length < 2) return null;
  for (const p of rot) {
    p[0] = snapCoord(p[0], xs, 2.0);
    p[1] = snapCoord(p[1], ys, 2.0);
  }
  for (let i = 0; i < n; i += 1) {
    const a = rot[i], b = rot[(i + 1) % n];
    if (Math.abs(a[1] - b[1]) > 2.0 && Math.abs(a[0] - b[0]) > 2.0) return null;
  }
  const polyArea = polygonAreaSqm(rot);
  const xRects = sweepStrips(rot, xs, true);
  const yRects = sweepStrips(rot, ys, false);
  const chosen = (xRects && yRects) ? (xRects.length <= yRects.length ? xRects : yRects) : (xRects || yRects);
  if (!chosen || chosen.length === 0 || chosen.length > 12) return null;
  const sumSqm = chosen.reduce((s, r) => s + (r.wMm / 1000) * (r.hMm / 1000), 0);
  if (Math.abs(sumSqm - polyArea) > 0.05) return null;
  return chosen;
}

function decomposeSingleLoop(rawPoints, cfg) {
  const dec = cfg?.decimals ?? 2;
  const angleTol = cfg?.angleToleranceDeg > 0 ? cfg.angleToleranceDeg : 1.0;
  const pts = simplifyPolygon(rawPoints, 1.0, 1.0);
  const geoSqm = polygonAreaSqm(pts);
  if (pts.length < 3 || geoSqm <= 0.0001) {
    return { success: false, shapeType: '不規則多邊形實測', terms: [], formulaAreaSqm: 0, geoSqm, reason: '輪廓頂點不足 3 點或面積為 0。' };
  }
  if (pts.length === 3) {
    for (let i = 0; i < 3; i += 1) {
      const prev = pts[(i + 2) % 3], cur = pts[i], next = pts[(i + 1) % 3];
      if (Math.abs(interiorAngleDeg(prev, cur, next) - 90) <= angleTol) {
        const l1 = dist(prev, cur) / 1000, l2 = dist(cur, next) / 1000;
        const a = roundHalfUp(Math.max(l1, l2), dec), b = roundHalfUp(Math.min(l1, l2), dec);
        return { success: true, shapeType: '三角形', terms: [`${fmt(a, dec)}×${fmt(b, dec)}÷2`], formulaAreaSqm: roundHalfUp(a * b / 2, dec), geoSqm, reason: '' };
      }
    }
    const baseM = Math.max(dist(pts[0], pts[1]), dist(pts[1], pts[2]), dist(pts[2], pts[0])) / 1000;
    const hM = 2 * geoSqm / baseM;
    const rB = roundHalfUp(baseM, dec), rH = roundHalfUp(hM, dec);
    return { success: true, shapeType: '三角形', terms: [`${fmt(rB, dec)}×${fmt(rH, dec)}÷2`], formulaAreaSqm: roundHalfUp(rB * rH / 2, dec), geoSqm, reason: '' };
  }
  if (pts.length === 4) {
    const allRight = [0, 1, 2, 3].every((i) => Math.abs(interiorAngleDeg(pts[(i + 3) % 4], pts[i], pts[(i + 1) % 4]) - 90) <= angleTol);
    if (allRight) {
      const d1 = dist(pts[0], pts[1]) / 1000, d2 = dist(pts[1], pts[2]) / 1000;
      const l = roundHalfUp(Math.max(d1, d2), dec), w = roundHalfUp(Math.min(d1, d2), dec);
      return { success: true, shapeType: '矩形', terms: [`${fmt(l, dec)}×${fmt(w, dec)}`], formulaAreaSqm: roundHalfUp(l * w, dec), geoSqm, reason: '' };
    }
    const p02 = areSegmentsParallel(pts[0], pts[1], pts[2], pts[3], angleTol);
    const p13 = areSegmentsParallel(pts[1], pts[2], pts[3], pts[0], angleTol);
    if (p02 || p13) {
      const b1 = (p02 ? dist(pts[0], pts[1]) : dist(pts[1], pts[2])) / 1000;
      const b2 = (p02 ? dist(pts[2], pts[3]) : dist(pts[3], pts[0])) / 1000;
      const shortB = roundHalfUp(Math.min(b1, b2), dec), longB = roundHalfUp(Math.max(b1, b2), dec);
      const rH = roundHalfUp((b1 + b2) > 1e-6 ? 2 * geoSqm / (b1 + b2) : 0, dec);
      return { success: true, shapeType: '梯形', terms: [`(${fmt(shortB, dec)}+${fmt(longB, dec)})×${fmt(rH, dec)}÷2`], formulaAreaSqm: roundHalfUp((shortB + longB) * rH / 2, dec), geoSqm, reason: '' };
    }
    return { success: false, shapeType: '不規則多邊形實測', terms: [], formulaAreaSqm: 0, geoSqm, reason: '四頂點但非矩形亦非梯形，依實測面積計入。' };
  }
  if (cfg?.enableOrthogonalDecomposition !== false) {
    const rects = tryDecomposeOrthogonal(pts, angleTol);
    if (rects) {
      const terms = [];
      let sum = 0;
      for (const r of rects) {
        const l = roundHalfUp(Math.max(r.wMm, r.hMm) / 1000, dec);
        const w = roundHalfUp(Math.min(r.wMm, r.hMm) / 1000, dec);
        sum += roundHalfUp(l * w, dec);
        terms.push(`${fmt(l, dec)}×${fmt(w, dec)}`);
      }
      return { success: true, shapeType: '正交分解矩形', terms, formulaAreaSqm: roundHalfUp(sum, dec), geoSqm, reason: '' };
    }
  }
  return { success: false, shapeType: '不規則多邊形實測', terms: [], formulaAreaSqm: 0, geoSqm, reason: `外環化簡後為 ${pts.length} 頂點不規則多邊形，依實測面積計入。` };
}

export function getEffectiveHighRiseLimit(rules) {
  const hr = rules?.highRiseRules || {};
  const isH2 = String(hr.occupancyGroup || '').trim().toUpperCase() === 'H-2';
  const grade = String(hr.finishGrade || 'nonCombustibleAll').trim();
  const mult = rules?.sprinklerMultiplier > 0 ? rules.sprinklerMultiplier : 2.0;

  let baseLim = hr.limitNonCombustibleSqm || 500;
  let articleClause = '建築技術規則 §83第3款';
  if (grade === 'general') {
    baseLim = isH2 ? (hr.limitH2UnfinishedSqm || 200) : (hr.limitUnfinishedSqm || 100);
    articleClause = isH2 ? '建築技術規則 §83第1款(H-2組)' : '建築技術規則 §83第1款';
  } else if (grade === 'nonCombustibleAbove120cm') {
    baseLim = isH2 ? (hr.limitH2FlameRetardantSqm || 400) : (hr.limitFlameRetardantSqm || 200);
    articleClause = isH2 ? '建築技術規則 §83第2款(H-2組)' : '建築技術規則 §83第2款';
  }
  if (hr.sprinklerDoubling) {
    return { limit: baseLim * mult, baseLimit: baseLim, articleClause: `${articleClause}＋自動滅火設備折半免計`, sprinkler: true };
  }
  return { limit: baseLim, baseLimit: baseLim, articleClause, sprinkler: false };
}

export function buildAreaFormulaItem(area, kind, floorNum, rules) {
  const cfg = rules?.formulaStandards || {};
  const dec = Math.max(0, Math.min(6, cfg.decimals ?? 2));
  const areaTol = cfg.areaToleranceSqm > 0 ? cfg.areaToleranceSqm : 0.05;
  const unit = cfg.areaUnitLabel || 'm²';
  const building = (area.building || '').trim() || '未分棟';
  const level = (area.level || '').trim() || '未指定樓層';
  const modelSqm = roundHalfUp(Number(area.areaSqm || 0), dec);

  const item = {
    elementId: area.elementId || 0,
    building,
    level,
    name: (area.name || '').trim() || '(未命名)',
    classCode: kind || 'UNKNOWN',
    compartmentType: area.compartmentType || '',
    comments: area.comments || '',
    shapeType: '模型面積實測',
    geometricFormula: `Revit面積實測 = ${fmt(modelSqm, dec)}`,
    formulaAreaSqm: modelSqm,
    modelAreaSqm: modelSqm,
    deltaSqm: 0,
    isDecomposed: false,
    withinTolerance: true,
    undecomposedReason: '',
    sprinklerFormula: '-',
    regulatoryFormula: '',
    codeArticle: '',
    status: 'PASS',
    viewId: area.viewId || 0,
  };

  const loops = area.boundaryLoops || [];
  if (loops.length === 0) {
    item.undecomposedReason = '未提供幾何邊界頂點（離線快照模式）';
  } else {
    const outerIdx = selectOuterLoopIndex(loops.map((l) => l.pointsMm || []));
    const outerLoop = loops[outerIdx];
    if (outerLoop.hasNonLinearEdge) {
      item.shapeType = '含弧邊實測';
      item.geometricFormula = `含弧邊/曲線輪廓，依 Revit 面積實測 = ${fmt(modelSqm, dec)}`;
      item.undecomposedReason = '外環含非直線段（弧或雲形線）';
    } else {
      const outerRes = decomposeSingleLoop(outerLoop.pointsMm, cfg);
      if (!outerRes.success) {
        item.shapeType = '不規則多邊形實測';
        item.geometricFormula = `多邊形輪廓，依 Revit 面積實測 = ${fmt(modelSqm, dec)}`;
        item.undecomposedReason = outerRes.reason;
      } else if (loops.length > 1) {
        const inners = loops.filter((_, idx) => idx !== outerIdx);
        let canDeduct = cfg.includeInnerLoopDeduction !== false && inners.length <= 6 && inners.every((il) => !il.hasNonLinearEdge);
        const innerRes = [];
        if (canDeduct) {
          for (const il of inners) {
            const ir = decomposeSingleLoop(il.pointsMm, cfg);
            if (!ir.success || ir.terms.length > 4) { canDeduct = false; break; }
            innerRes.push(ir);
          }
        }
        if (canDeduct) {
          const netFormula = roundHalfUp(outerRes.formulaAreaSqm - innerRes.reduce((s, x) => s + x.formulaAreaSqm, 0), dec);
          const refArea = area.areaSqm > 0.001 ? Number(area.areaSqm) : (outerRes.geoSqm - innerRes.reduce((s, x) => s + x.geoSqm, 0));
          const delta = Math.abs(netFormula - refArea);
          const minusStr = innerRes.flatMap((x) => x.terms).map((t) => ` - ${t}`).join('');
          item.shapeType = '含內環扣除';
          item.geometricFormula = `${outerRes.terms.join(' + ')}${minusStr} = ${fmt(netFormula, dec)}`;
          item.formulaAreaSqm = netFormula;
          item.deltaSqm = roundHalfUp(delta, 4);
          item.isDecomposed = true;
          item.withinTolerance = delta <= areaTol;
          if (!item.withinTolerance) item.undecomposedReason = `算式淨面積與實測面積差 ${fmt(delta, 3)} m² 超過容差`;
        } else {
          item.shapeType = '含內環實測';
          item.geometricFormula = `含 ${inners.length} 處內環鏤空（豎道/天井），依 Revit 實測 = ${fmt(modelSqm, dec)}`;
          item.undecomposedReason = `邊界含 ${inners.length} 處複雜內環鏤空`;
        }
      } else {
        const refArea = area.areaSqm > 0.001 ? Number(area.areaSqm) : outerRes.geoSqm;
        const delta = Math.abs(outerRes.formulaAreaSqm - refArea);
        item.shapeType = outerRes.shapeType;
        item.geometricFormula = `${outerRes.terms.join(' + ')} = ${fmt(outerRes.formulaAreaSqm, dec)}`;
        item.formulaAreaSqm = outerRes.formulaAreaSqm;
        item.deltaSqm = roundHalfUp(delta, 4);
        item.isDecomposed = true;
        item.withinTolerance = delta <= areaTol;
        if (!item.withinTolerance) item.undecomposedReason = `算式乘積與實測幾何面積差 ${fmt(delta, 3)} m² 超過容差`;
      }
    }
  }

  const mult = rules?.sprinklerMultiplier > 0 ? rules.sprinklerMultiplier : 2.0;
  const shaftLimit = rules?.verticalShaftMaxCumulativeSqm || 1500;
  const hrCfg = rules?.highRiseRules || {};
  const isHighRise = hrCfg.enabled && floorNum !== null && floorNum >= (hrCfg.floorThreshold || 11);

  if (item.classCode === 'C') {
    if (isHighRise) {
      const hr = getEffectiveHighRiseLimit(rules);
      item.codeArticle = hr.articleClause;
      if (hr.sprinkler) {
        const disc = roundHalfUp(Number(area.areaSqm) / mult, dec);
        const ok = Number(area.areaSqm) <= hr.limit;
        item.sprinklerFormula = `${fmtComma(area.areaSqm, dec)} × (1 - 1/2) = ${fmtComma(disc, dec)} ${unit}`;
        item.regulatoryFormula = `${item.sprinklerFormula} ${ok ? '<=' : '>'} ${fmtComma(hr.baseLimit, 0)} ${unit} (§83)${ok ? ' ......OK!' : ' ......NG!'}`;
        item.status = ok ? 'PASS' : 'WARNING';
      } else {
        const ok = Number(area.areaSqm) <= hr.limit;
        item.sprinklerFormula = '無自動滅火折半';
        item.regulatoryFormula = `${fmtComma(area.areaSqm, dec)} ${unit} ${ok ? '<=' : '>'} ${fmtComma(hr.limit, 0)} ${unit} (§83)${ok ? ' ......OK!' : ' ......NG!'}`;
        item.status = ok ? 'PASS' : 'WARNING';
      }
    } else {
      const baseLim = rules?.generalLimitSqm || 1500;
      const effLim = baseLim * (rules?.sprinklerDoublingEnabled ? mult : 1);
      if (rules?.sprinklerDoublingEnabled) {
        const disc = roundHalfUp(Number(area.areaSqm) / mult, dec);
        const ok = Number(area.areaSqm) <= effLim;
        item.codeArticle = '建築技術規則 §79第1、2項';
        item.sprinklerFormula = `${fmtComma(area.areaSqm, dec)} × (1 - 1/2) = ${fmtComma(disc, dec)} ${unit}`;
        item.regulatoryFormula = `${item.sprinklerFormula} ${ok ? '<=' : '>'} ${fmtComma(baseLim, 0)} ${unit} (§79折半免計)${ok ? ' ......OK!' : ' ......NG!'}`;
        item.status = ok ? 'PASS' : 'BLOCKER';
      } else {
        const ok = Number(area.areaSqm) <= effLim;
        item.codeArticle = '建築技術規則 §79第1項';
        item.sprinklerFormula = '無自動滅火折半';
        item.regulatoryFormula = `${fmtComma(area.areaSqm, dec)} ${unit} ${ok ? '<=' : '>'} ${fmtComma(effLim, 0)} ${unit} (§79)${ok ? ' ......OK!' : ' ......NG!'}`;
        item.status = ok ? 'PASS' : 'BLOCKER';
      }
    }
  } else if (item.classCode === 'A') {
    item.codeArticle = '建築技術規則 §79-1';
    item.sprinklerFormula = '§79-1 免受面積限制';
    item.regulatoryFormula = `${fmtComma(area.areaSqm, dec)} ${unit}，依建技規§79-1自成一區劃 ......OK!`;
    item.status = 'PASS';
  } else if (item.classCode === 'B') {
    const grp = (area.shaftGroup || '').trim() || '(依名稱分組)';
    item.codeArticle = '建築技術規則 §79-2';
    item.sprinklerFormula = '§79-2 跨層累計';
    item.regulatoryFormula = `本層 ${fmtComma(area.areaSqm, dec)} ${unit}，併入豎道群組 ${grp} 累計 (< ${fmtComma(shaftLimit, 0)} ${unit})`;
    item.status = 'PASS';
  } else {
    item.codeArticle = '分類待補';
    item.regulatoryFormula = '區劃類型未歸類 ......NG!';
    item.status = 'BLOCKER';
  }

  if (item.isDecomposed && !item.withinTolerance && item.status === 'PASS') {
    item.status = 'WARNING';
  }
  return item;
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
  const hrInfo = getEffectiveHighRiseLimit(rules);
  const effHighRiseLimit = hrInfo.limit;
  const shaftLimit = rules.verticalShaftMaxCumulativeSqm || 1500;
  const shaftWarn = shaftLimit * (rules.verticalShaftWarnRatio || 0.9);
  const ds = rules.drawingStandards || {};
  const formulaCfg = rules.formulaStandards || {};
  const formulaDecimals = Math.max(0, Math.min(6, formulaCfg.decimals ?? 2));
  const formulaUnit = formulaCfg.areaUnitLabel || 'm²';
  const kitchenKeywords = rules.kitchenKeywords || ['廚房', '商業廚房', '中央廚房', '營業廚房', '配膳廚房'];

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
  const formulaItems = [];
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

    const parsedFloor = parseFloorNumber(level);
    validAreas.push({ ...a, building, level, areaSqm, kind, floorNum: parsedFloor });
    const fItem = buildAreaFormulaItem(a, kind, parsedFloor, rules);
    formulaItems.push(fItem);
    if (fItem.isDecomposed && !fItem.withinTolerance) {
      addIssue({
        code: 'FC-08-FORMULA-MISMATCH', group: 'FC-08', severity: 'WARNING', codeArticle: '建照面積計算式對帳',
        building, level, targetName: fItem.name,
        message: `面積計算式乘積 (${fItem.formulaAreaSqm.toFixed(2)} m²) 與模型實測面積 (${fItem.modelAreaSqm.toFixed(2)} m²) 誤差達 ${fItem.deltaSqm.toFixed(3)} m²。`,
        measuredValue: fItem.geometricFormula, limitValue: `誤差 <= ${(formulaCfg.areaToleranceSqm || 0.05).toFixed(2)} m²`,
        suggestion: '確認區劃邊界是否為真矩形／三角形或正交折線，或微調對齊邊界。',
        elementIds: eIds, viewId: a.viewId || 0,
      });
    }

    const fKey = `${building}::${level}`;
    if (!floorBuckets.has(fKey)) {
      floorBuckets.set(fKey, {
        building, level, floorNumber: parsedFloor,
        cCount: 0, cAreaSqm: 0, cMaxAreaSqm: 0,
        aCount: 0, aAreaSqm: 0, bCount: 0, bAreaSqm: 0,
        totalAreaSqm: 0, hasBlocker: false, hasWarning: false,
      });
    }
    const fb = floorBuckets.get(fKey);
    fb.totalAreaSqm += areaSqm;

    const nameKey = `${fKey}::${(a.name || '').trim()}`;
    if ((a.name || '').trim()) {
      cNameCounter.set(nameKey, [...(cNameCounter.get(nameKey) || []), a]);
    }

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
          code: 'FC-02-HIGHRISE', group: 'FC-02', severity: 'WARNING', codeArticle: `${hrInfo.articleClause} / §242`,
          building, level, targetName: a.name,
          message: `${level} 為 ${hrCfg.floorThreshold || 11}F 以上樓層，單區面積 ${areaSqm.toFixed(2)} m² 超過 ${hrInfo.articleClause} 門檻 ${effHighRiseLimit.toFixed(0)} m²。`,
          measuredValue: `${areaSqm.toFixed(2)} m²`, limitValue: `<= ${effHighRiseLimit.toFixed(0)} m² (11F+)`,
          suggestion: '依 §83 確認本層用途類組（一般／H-2）、室內裝修耐燃一級範圍及自動滅火折半條件。',
          elementIds: eIds, viewId: a.viewId || 0,
        });
      }

      const cHay = `${a.name || ''} ${a.comments || ''}`;
      const hitKitchen = kitchenKeywords.find((k) => cHay.includes(k));
      if (hitKitchen) {
        const mixedNonKitchen = ['大廳', '商場', '餐廳', '辦公', '走廊', '座位', '一般', '販賣', '飲食'].some((k) => cHay.includes(k));
        if (areaSqm > 200 || (areaSqm > 100 && mixedNonKitchen)) {
          fb.hasWarning = true;
          addIssue({
            code: 'FC-04-KITCHEN', group: 'FC-04', severity: 'WARNING', codeArticle: '建築技術規則 §86第2款',
            building, level, targetName: a.name,
            message: `C 類區劃（${areaSqm.toFixed(2)} m²）含商業／餐飲廚房關鍵字「${hitKitchen}」，且疑似未與用餐區或鄰接空間獨立分隔。`,
            measuredValue: `${areaSqm.toFixed(2)} m²`, limitValue: '§86 廚房應獨立 1hr 區劃',
            suggestion: '依建技規 §86 第 2 款，B-3 組廚房須以具 1 小時防火時效牆壁及防火門窗獨立區劃，並採耐燃一級材料裝修。',
            elementIds: eIds, viewId: a.viewId || 0,
          });
        }
      }

      const mb = cMicroBuckets.get(fKey) || { count: 0, total: 0, ids: [], viewId: a.viewId || 0, building, level };
      mb.count += 1; mb.total += areaSqm; if (a.elementId) mb.ids.push(a.elementId);
      cMicroBuckets.set(fKey, mb);

      if (areaSqm > (ds.highFireLoadContainerThresholdSqm || 300)) {
        const hitKw = (rules.highFireLoadKeywords || []).find((k) => cHay.includes(k));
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
      shaftBuckets.set(key, { building: a.building, shaftGroup: grp, levels: new Set(), areas: [], sum: 0, ids: [], viewId: a.viewId || 0 });
    }
    const sb = shaftBuckets.get(key);
    sb.levels.add(a.level);
    sb.areas.push(a);
    sb.sum += a.areaSqm;
    if (a.elementId) sb.ids.push(a.elementId);
  }

  const shaftSummaries = [];
  let bMaxCumulativeSqm = 0;
  for (const [, sb] of shaftBuckets.entries()) {
    const orderedLevels = [...sb.levels].sort((a, b) => floorSortRank(a, parseFloorNumber(a)) - floorSortRank(b, parseFloorNumber(b)));
    const levelCount = orderedLevels.length;
    const isIso = (rules.flagSingleFloorIsolatedShaft !== false) && levelCount === 1;
    let status = 'PASS';

    const orderedAreas = [...sb.areas].sort((a, b) => {
      const r = floorSortRank(a.level, a.floorNum) - floorSortRank(b.level, b.floorNum);
      return r !== 0 ? r : naturalKey(a.name).localeCompare(naturalKey(b.name));
    });
    const descList = [...new Set(orderedAreas.map((x) => (x.comments || '').trim()).filter(Boolean))].slice(0, 3);
    const spaceDescription = descList.join(' / ');
    const descPart = spaceDescription ? ` (${spaceDescription})` : '';
    const verdict = `${sb.sum < shaftLimit ? ' < ' : ' >= '}${fmtComma(shaftLimit, 0)}${formulaUnit}${sb.sum < shaftLimit ? ' ......OK!' : ' ......NG!'}`;
    const compactFormula = `區劃 ${sb.shaftGroup}${descPart}: ${orderedAreas.map((a) => a.name || sb.shaftGroup).join('+')} = ${fmt(sb.sum, formulaDecimals)}${formulaUnit}${verdict}`;
    const detailedFormula = `區劃 ${sb.shaftGroup}${descPart}: ${orderedAreas.map((a) => `${a.name || sb.shaftGroup}(${fmt(a.areaSqm, formulaDecimals)})`).join('+')} = ${fmt(sb.sum, formulaDecimals)}${formulaUnit}${verdict}`;

    if (sb.sum >= shaftLimit) {
      status = 'BLOCKER';
      addIssue({
        code: 'FC-03-SUM-OVER', group: 'FC-03', severity: 'BLOCKER', codeArticle: '建築技術規則 §79-2',
        building: sb.building, level: orderedLevels.join(', '), targetName: sb.shaftGroup,
        message: `垂直豎道群組「${sb.shaftGroup}」跨 ${levelCount} 層累計面積 ${sb.sum.toFixed(2)} m² 違反 < ${shaftLimit.toFixed(0)} m² 上限。`,
        measuredValue: `${sb.sum.toFixed(2)} m²`, limitValue: `< ${shaftLimit.toFixed(0)} m²`,
        suggestion: '依 §79-2 檢討分段防火樓板區劃或確認井道面積界線。',
        elementIds: sb.ids, viewId: sb.viewId,
      });
    } else if (sb.sum >= shaftWarn) {
      status = 'WARNING';
      addIssue({
        code: 'FC-03-SUM-WARN', group: 'FC-03', severity: 'WARNING', codeArticle: '建築技術規則 §79-2',
        building: sb.building, level: orderedLevels.join(', '), targetName: sb.shaftGroup,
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
        building: sb.building, level: orderedLevels.join(', '), targetName: sb.shaftGroup,
        message: `B 類豎道「${sb.shaftGroup}」僅存在於單一樓層（${orderedLevels.join(', ')}），疑似單層獨立空間誤分類。`,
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
      levelsText: orderedLevels.join(', '),
      cumulativeAreaSqm: Number(sb.sum.toFixed(2)),
      limitSqm: shaftLimit,
      utilizationPct: Number(((sb.sum / shaftLimit) * 100).toFixed(1)),
      isIsolatedSingleFloor: isIso,
      status,
      spaceDescription,
      compactFormula,
      detailedFormula,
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

  // FC-07 Fire Doors & Smoke Doors
  if (rules.fireDoorCheck?.enabled) {
    if (Array.isArray(snapshot.fireDoorsMissingRating) && snapshot.fireDoorsMissingRating.length > 0) {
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
    if (rules.fireDoorCheck.smokeCheckEnabled !== false && Array.isArray(snapshot.smokeDoorsMissingMarking) && snapshot.smokeDoorsMissingMarking.length > 0) {
      const cnt = snapshot.smokeDoorsMissingMarking.length;
      addIssue({
        code: 'FC-07-SMOKE-DOOR', group: 'FC-07', severity: 'WARNING', codeArticle: '建築技術規則 §79-2 / §242',
        targetName: `豎道／梯間門共 ${cnt} 樘`,
        message: `偵測到 ${cnt} 樘位於昇降機／安全梯／排煙室／管道間之門或維修門，類型名稱與 Fire Rating 均未明確標示「遮煙」或 F60A/F60B。`,
        measuredValue: `${cnt} 樘未標遮煙`, limitValue: '應具 1hr 防火＋遮煙性能',
        suggestion: '依 §79-2 及 §242 規定，安全梯門、昇降機道出入口及管道間維修門應明確標註 1 小時防火時效及遮煙性能。',
        elementIds: snapshot.smokeDoorsMissingMarking.slice(0, 20),
      });
    }
  }

  // FC-08 Drawing standards, TextNote ellipsis & sync & formula coverage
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

  if (formulaCfg.requireFormulaNoteInViews !== false && validAreas.length > 0) {
    const hasFormulaText = (snapshot.textNotes || []).some((tn) => {
      const t = String(tn.text || '');
      return t.includes('計算式') || (t.includes('防火區劃') && t.includes('=')) || ((t.includes('×') || t.includes('÷')) && t.includes('='));
    });
    if (!hasFormulaText && !snapshot.hasRegulationFormulaLegendView) {
      addIssue({
        code: 'FC-08-NO-FORMULA', group: 'FC-08', severity: 'INFO', codeArticle: '建照面積計算式完整度',
        targetName: '防火區劃計算式與法規檢討',
        message: '目前防火區劃視圖與圖例尚未放置「各層面積計算式」及「法規／垂直豎道檢討說明」。',
        measuredValue: '0 處算式', limitValue: '每層平面＋總檢討視圖',
        suggestion: '建議透過「防火區劃 底盤建置」精靈一鍵自動產生各層計算式與法規檢討總表。',
      });
    }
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

  formulaItems.sort((a, b) => {
    const bCmp = a.building.localeCompare(b.building);
    if (bCmp !== 0) return bCmp;
    const fCmp = floorSortRank(a.level, parseFloorNumber(a.level)) - floorSortRank(b.level, parseFloorNumber(b.level));
    if (fCmp !== 0) return fCmp;
    const ord = { A: 0, C: 1, B: 2 };
    const cCmp = (ord[a.classCode] ?? 3) - (ord[b.classCode] ?? 3);
    if (cCmp !== 0) return cCmp;
    return naturalKey(a.name).localeCompare(naturalKey(b.name));
  });

  const floorSummaries = [...floorBuckets.values()].map((fb) => {
    const aR = roundHalfUp(fb.aAreaSqm, formulaDecimals);
    const cR = roundHalfUp(fb.cAreaSqm, formulaDecimals);
    const bR = roundHalfUp(fb.bAreaSqm, formulaDecimals);
    const tR = roundHalfUp(fb.totalAreaSqm, formulaDecimals);
    const calculationFormula = `A(${fmtComma(aR, formulaDecimals)}) + C(${fmtComma(cR, formulaDecimals)}) + B(${fmtComma(bR, formulaDecimals)}) = ${fmtComma(tR, formulaDecimals)} ${formulaUnit}`;
    return {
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
      calculationFormula,
    };
  });

  const blockerCount = issues.filter((i) => i.severity === 'BLOCKER').length;
  const warningCount = issues.filter((i) => i.severity === 'WARNING').length;
  const infoCount = issues.filter((i) => i.severity === 'INFO').length;

  const resObj = {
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
      formulaTotalCount: formulaItems.length,
      formulaDecomposedCount: formulaItems.filter((f) => f.isDecomposed).length,
      formulaMismatchCount: formulaItems.filter((f) => f.isDecomposed && !f.withinTolerance).length,
    },
    issues,
    floorSummaries,
    shaftSummaries,
    reconciliations,
    formulaItems,
    permitFormulaReportText: '',
  };

  const txtLines = [
    `建照送審 — 防火區劃面積計算式總表（專案：${resObj.meta.documentTitle}）`,
    ...floorSummaries.map((f) => `[${f.building}/${f.level}] ${f.calculationFormula}`),
    ...shaftSummaries.map((s) => `[${s.building}] ${s.detailedFormula}`),
  ];
  resObj.permitFormulaReportText = txtLines.join('\r\n');
  return resObj;
}

export function exportFireReports(result, outDir) {
  fs.mkdirSync(outDir, { recursive: true });
  const htmlPath = path.join(outDir, 'fire-qa-report.html');
  const xlsxPath = path.join(outDir, 'fire-qa-signoff.xlsx');
  writeFireHtml(result, htmlPath);
  writeXlsx(xlsxPath, [
    {
      name: '總覽摘要',
      columns: [{ header: '項目', width: 28 }, { header: '數值', width: 32 }, { header: '說明', width: 52 }],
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
        ['幾何算式可拆解筆數', `${result.summary.formulaDecomposedCount} / ${result.summary.formulaTotalCount}`, '矩形／三角形／梯形／正交分解／內環扣除'],
        ['計算式對帳異常數', result.summary.formulaMismatchCount, '算式面積與實測面積誤差超限筆數'],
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
        { header: '本層面積計算式', width: 46 },
      ],
      rows: result.floorSummaries.map((f) => [f.building, f.level, f.cCount, f.cAreaSqm, f.cMaxAreaSqm, f.aAreaSqm, f.bAreaSqm, f.status, f.calculationFormula || '']),
    },
    {
      name: '垂直豎道跨層累計',
      rowSeverityColIndex: 6,
      columns: [
        { header: '棟別', width: 16 }, { header: '豎道群組編號', width: 18 }, { header: '層數', width: 10 },
        { header: '涵蓋樓層', width: 26 }, { header: '累計面積(m²)', width: 15 }, { header: '法規上限(m²)', width: 15 },
        { header: '狀態', width: 12 }, { header: '空間說明', width: 24 }, { header: '逐層展開計算式(建照詳列)', width: 54 },
      ],
      rows: result.shaftSummaries.map((s) => [s.building, s.shaftGroup, s.levelCount, s.levelsText, s.cumulativeAreaSqm, s.limitSqm, s.status, s.spaceDescription || '', s.detailedFormula || '']),
    },
    {
      name: '建照面積計算式清冊',
      rowSeverityColIndex: 13,
      columns: [
        { header: '棟別', width: 14 }, { header: '樓層', width: 12 }, { header: '區劃編碼', width: 14 },
        { header: '分類', width: 8 }, { header: '空間用途(備註)', width: 24 }, { header: '形狀判別', width: 16 },
        { header: '幾何詳列計算式(m)', width: 34 }, { header: '算式面積(m²)', width: 14 }, { header: '實測面積(m²)', width: 14 },
        { header: '對帳差(m²)', width: 12 }, { header: '撒水折半計算式', width: 26 }, { header: '法規檢討計算式', width: 42 },
        { header: '法規依據', width: 24 }, { header: '判定', width: 12 },
      ],
      rows: (result.formulaItems || []).map((fi) => [
        fi.building, fi.level, fi.name, fi.classCode, fi.comments, fi.shapeType,
        fi.geometricFormula, fi.formulaAreaSqm, fi.modelAreaSqm, fi.deltaSqm,
        fi.sprinklerFormula, fi.regulatoryFormula, fi.codeArticle, fi.status,
      ]),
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
