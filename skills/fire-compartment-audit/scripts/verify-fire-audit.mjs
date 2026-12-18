#!/usr/bin/env node
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { buildAreaFormulaItem, evaluateFireSnapshot, exportFireReports, parseFloorNumber } from './fire-audit-engine.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const RULES_DIR = path.resolve(__dirname, '..', 'rules');

const strictRules = JSON.parse(fs.readFileSync(path.join(RULES_DIR, 'tw-fire-strict-1500.preset.json'), 'utf8'));
const sprinklerRules = JSON.parse(fs.readFileSync(path.join(RULES_DIR, 'tw-fire-sprinkler-3000.preset.json'), 'utf8'));

assert.equal(parseFloorNumber('1F'), 1);
assert.equal(parseFloorNumber('11F'), 11);
assert.equal(parseFloorNumber('B2F'), -2);
assert.equal(parseFloorNumber('R1F'), null);
assert.equal(parseFloorNumber('RF'), null);
assert.equal(parseFloorNumber('地下1層'), -1);

// Geometry & Permit Formula Tests
const rectFormula = buildAreaFormulaItem({
  elementId: 1, name: '1C1', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 85.68, isPlaced: true,
  boundaryLoops: [{
    hasNonLinearEdge: false,
    pointsMm: [[0, 0], [5000, 0], [10200, 0], [10200, 8400], [4000, 8400], [0, 8400]],
  }],
}, 'C', 1, strictRules);
assert.equal(rectFormula.shapeType, '矩形');
assert.equal(rectFormula.geometricFormula, '10.20×8.40 = 85.68');
assert.equal(rectFormula.isDecomposed, true);
assert.equal(rectFormula.withinTolerance, true);

const triFormula = buildAreaFormulaItem({
  elementId: 2, name: '1C2', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 9.0, isPlaced: true,
  boundaryLoops: [{ hasNonLinearEdge: false, pointsMm: [[0, 0], [6000, 0], [0, 3000]] }],
}, 'C', 1, strictRules);
assert.equal(triFormula.shapeType, '三角形');
assert.equal(triFormula.geometricFormula, '6.00×3.00÷2 = 9.00');

const trapFormula = buildAreaFormulaItem({
  elementId: 3, name: '1C3', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 30.0, isPlaced: true,
  boundaryLoops: [{ hasNonLinearEdge: false, pointsMm: [[0, 0], [8000, 0], [6000, 5000], [2000, 5000]] }],
}, 'C', 1, strictRules);
assert.equal(trapFormula.shapeType, '梯形');
assert.equal(trapFormula.geometricFormula, '(4.00+8.00)×5.00÷2 = 30.00');

const lShapeFormula = buildAreaFormulaItem({
  elementId: 4, name: '1C4', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 88.0, isPlaced: true,
  boundaryLoops: [{ hasNonLinearEdge: false, pointsMm: [[0, 0], [12000, 0], [12000, 6000], [4000, 6000], [4000, 10000], [0, 10000]] }],
}, 'C', 1, strictRules);
assert.equal(lShapeFormula.shapeType, '正交分解矩形');
assert.equal(lShapeFormula.formulaAreaSqm, 88.0);

const innerHoleFormula = buildAreaFormulaItem({
  elementId: 5, name: '1C5', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 288.0, isPlaced: true,
  boundaryLoops: [
    { hasNonLinearEdge: false, pointsMm: [[2000, 2000], [6000, 2000], [6000, 5000], [2000, 5000]] }, // inner loop first!
    { hasNonLinearEdge: false, pointsMm: [[0, 0], [20000, 0], [20000, 15000], [0, 15000]] },
  ],
}, 'C', 1, strictRules);
assert.equal(innerHoleFormula.shapeType, '含內環扣除');
assert.equal(innerHoleFormula.geometricFormula, '20.00×15.00 - 4.00×3.00 = 288.00');

const syntheticSnapshot = {
  documentTitle: 'Synthetic_FireCompartment_Model',
  fireSchemeFound: true,
  fireSchemeName: '防火區劃面積',
  referenceSchemeFound: true,
  referenceSchemeName: '建築樓地板面積',
  missingSharedParams: [],
  usedLegacyTypeAlias: false,
  areas: [
    {
      elementId: 101, name: '1C1', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 1620.5, isPlaced: true, comments: '大廳與辦公走廊', viewId: 10,
      boundaryLoops: [{ hasNonLinearEdge: false, pointsMm: [[0, 0], [40000, 0], [40000, 40512.5], [0, 40512.5]] }],
    },
    { elementId: 102, name: '2C1', level: '2F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 1380.0, isPlaced: true, comments: '一般辦公含高壓變電站', viewId: 11 },
    { elementId: 103, name: '11C1', level: '11F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 620.0, isPlaced: true, comments: '高層辦公區', viewId: 12 },
    { elementId: 104, name: 'B2A', level: 'B2F', building: '地下室', compartmentType: '停車空間／大空間自成區劃', areaSqm: 4200.0, isPlaced: true, comments: '地下停車場與車道', viewId: 13 },
    { elementId: 105, name: '1B1', level: '1F', building: 'A棟', compartmentType: '垂直豎道區劃', shaftGroup: 'B1', areaSqm: 800.0, isPlaced: true, comments: '安全梯A', viewId: 10 },
    { elementId: 106, name: '2B1', level: '2F', building: 'A棟', compartmentType: '垂直豎道區劃', shaftGroup: 'B1', areaSqm: 780.0, isPlaced: true, comments: '安全梯A', viewId: 11 },
    { elementId: 107, name: '3B9', level: '3F', building: 'A棟', compartmentType: '垂直豎道區劃', shaftGroup: 'B9', areaSqm: 45.0, isPlaced: true, viewId: 14 },
    { elementId: 108, name: '4C1', level: '4F', building: 'A棟', compartmentType: '垂直束道區劃', areaSqm: 20.0, isPlaced: true, viewId: 15 },
    { elementId: 109, name: '5C_BAD', level: '5F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 0, isPlaced: false, viewId: 16 },
    { elementId: 110, name: '1C2', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 180.0, isPlaced: true, comments: '餐廳與商業廚房', viewId: 10 },
    {
      elementId: 111, name: '1C3', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 120.0, isPlaced: true, comments: '算式誤差測試', viewId: 10,
      boundaryLoops: [{ hasNonLinearEdge: false, pointsMm: [[0, 0], [10000, 0], [10000, 10000], [0, 10000]] }],
    },
  ],
  referenceFloorTotalsSqm: {
    '1F': 2720.5,
    '2F': 2000.0,
    'R1F': 320.0,
  },
  fireDoorsMissingRating: [2001, 2002],
  smokeDoorsMissingMarking: [2003],
  textNotes: [
    { elementId: 3001, level: '1F', text: '1F總面積 900.00 ㎡ < 1,500 ㎡ …OK!', statedAreaSqm: 900.0, expectedFloorAreaSqm: 2720.5, viewId: 10 },
  ],
  missingPureLegendView: true,
  hasRegulationFormulaLegendView: false,
  areaPlanViews: [
    { viewId: 10, viewName: '1F 防火區劃平面圖', level: '1F', hasViewTemplate: false, isPlacedOnSheet: true, areaBoundaryLinesVisible: true, untaggedAreaCount: 1, overlappingTagCount: 1 },
  ],
};

const strictRes = evaluateFireSnapshot(syntheticSnapshot, strictRules);
const strictCodes = new Set(strictRes.issues.map((i) => i.code));
for (const expected of [
  'FC-02-OVER', 'FC-02-WARN', 'FC-02-HIGHRISE',
  'FC-03-SUM-OVER', 'FC-03-ISOLATED',
  'FC-04-HIGH-FIRE-LOAD', 'FC-04-KITCHEN',
  'FC-01-TYPO', 'FC-01-UNPLACED',
  'FC-06-MISSING-FLOOR', 'FC-06-DRIFT',
  'FC-07-DOOR-RATING', 'FC-07-SMOKE-DOOR',
  'FC-08-TEXT-ELLIPSIS', 'FC-08-TEXT-DRIFT', 'FC-08-NO-LEGEND', 'FC-08-NO-FORMULA', 'FC-08-FORMULA-MISMATCH',
  'FC-08-VIEW-TEMPLATE', 'FC-08-BOUNDARY-VIS', 'FC-08-UNTAGGED', 'FC-08-TAG-OVERLAP',
]) {
  assert.ok(strictCodes.has(expected), `預期應檢出規則碼 ${expected}`);
}

const hrIssue = strictRes.issues.find((i) => i.code === 'FC-02-HIGHRISE');
assert.ok(hrIssue.codeArticle.includes('§83'), '11F+ 高層檢核應正確引用 §83');

const b1Shaft = strictRes.shaftSummaries.find((s) => s.shaftGroup === 'B1');
assert.ok(b1Shaft.detailedFormula.includes('1B1(800.00)+2B1(780.00) = 1580.00m²'), '豎道計算式應依樓層展開');

const sprinklerRes = evaluateFireSnapshot(syntheticSnapshot, sprinklerRules);
const sprinklerCodes = new Set(sprinklerRes.issues.map((i) => i.code));
assert.ok(!sprinklerCodes.has('FC-02-OVER'), '撒水 3000m² 模式下 1620.5m² 不應觸發 FC-02-OVER');
assert.ok(sprinklerCodes.has('FC-03-SUM-OVER'), 'B 類豎道累計在撒水模式下仍應維持 < 1500m²');
const sp1C1 = sprinklerRes.formulaItems.find((f) => f.name === '1C1');
assert.ok(sp1C1.sprinklerFormula.includes('× (1 - 1/2)'), '撒水模式應列出 §79 折半計算式');

const tmpOut = fs.mkdtempSync(path.join(os.tmpdir(), 'fire-qa-verify-'));
try {
  const { htmlPath, xlsxPath } = exportFireReports(strictRes, tmpOut);
  const html = fs.readFileSync(htmlPath, 'utf8');
  assert.ok(!html.includes('http://') && !html.includes('https://'), 'HTML 報告不可含外部 http/https 參照');
  assert.ok(html.includes('建照面積計算式清冊'));

  if (process.platform === 'win32') {
    const psCmd = `Add-Type -AssemblyName System.IO.Compression.FileSystem; $z=[System.IO.Compression.ZipFile]::OpenRead('${xlsxPath.replace(/'/g, "''")}'); if($z.Entries.Count -ne 12){ throw "Expected 12 zip entries for 6 sheets, got $($z.Entries.Count)" }; foreach($e in $z.Entries){ if($e.FullName -match '\\.(xml|rels)$'){ $sr=New-Object System.IO.StreamReader($e.Open()); $x=[xml]$sr.ReadToEnd(); $sr.Close() } }; $z.Dispose(); Write-Output 'XLSX_XML_VALID'`;
    const out = execFileSync('powershell', ['-NoProfile', '-Command', psCmd], { encoding: 'utf8' });
    assert.ok(out.includes('XLSX_XML_VALID'));
  }

  console.log('ALL_NODE_FIRE_AUDIT_VERIFICATIONS_PASSED');
} finally {
  fs.rmSync(tmpOut, { recursive: true, force: true });
}
