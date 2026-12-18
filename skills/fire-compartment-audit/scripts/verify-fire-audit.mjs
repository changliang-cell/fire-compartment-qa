#!/usr/bin/env node
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { evaluateFireSnapshot, exportFireReports, parseFloorNumber } from './fire-audit-engine.mjs';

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

const syntheticSnapshot = {
  documentTitle: 'Synthetic_FireCompartment_Model',
  fireSchemeFound: true,
  fireSchemeName: '防火區劃面積',
  referenceSchemeFound: true,
  referenceSchemeName: '建築樓地板面積',
  missingSharedParams: [],
  usedLegacyTypeAlias: false,
  areas: [
    { elementId: 101, name: '1C1', level: '1F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 1620.5, isPlaced: true, comments: '大廳與辦公走廊', viewId: 10 },
    { elementId: 102, name: '2C1', level: '2F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 1380.0, isPlaced: true, comments: '一般辦公含高壓變電站', viewId: 11 },
    { elementId: 103, name: '11C1', level: '11F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 620.0, isPlaced: true, comments: '高層辦公區', viewId: 12 },
    { elementId: 104, name: 'B2A', level: 'B2F', building: '地下室', compartmentType: '停車空間／大空間自成區劃', areaSqm: 4200.0, isPlaced: true, comments: '地下停車場與車道', viewId: 13 },
    { elementId: 105, name: '1B1', level: '1F', building: 'A棟', compartmentType: '垂直豎道區劃', shaftGroup: 'B1', areaSqm: 800.0, isPlaced: true, viewId: 10 },
    { elementId: 106, name: '2B1', level: '2F', building: 'A棟', compartmentType: '垂直豎道區劃', shaftGroup: 'B1', areaSqm: 780.0, isPlaced: true, viewId: 11 },
    { elementId: 107, name: '3B9', level: '3F', building: 'A棟', compartmentType: '垂直豎道區劃', shaftGroup: 'B9', areaSqm: 45.0, isPlaced: true, viewId: 14 },
    { elementId: 108, name: '4C1', level: '4F', building: 'A棟', compartmentType: '垂直束道區劃', areaSqm: 20.0, isPlaced: true, viewId: 15 },
    { elementId: 109, name: '5C_BAD', level: '5F', building: 'A棟', compartmentType: '一小時防火時效', areaSqm: 0, isPlaced: false, viewId: 16 },
  ],
  referenceFloorTotalsSqm: {
    '1F': 2420.5,
    '2F': 2000.0,
    'R1F': 320.0,
  },
  fireDoorsMissingRating: [2001, 2002],
  textNotes: [
    { elementId: 3001, level: '1F', text: '1F防火區劃總面積 900.00 ㎡ < 1,500 ㎡ …OK!', statedAreaSqm: 900.0, expectedFloorAreaSqm: 2420.5, viewId: 10 },
  ],
  missingPureLegendView: true,
  areaPlanViews: [
    { viewId: 10, viewName: '1F 防火區劃平面圖', level: '1F', hasViewTemplate: false, isPlacedOnSheet: true, areaBoundaryLinesVisible: true, untaggedAreaCount: 1, overlappingTagCount: 1 },
  ],
};

const strictRes = evaluateFireSnapshot(syntheticSnapshot, strictRules);
const strictCodes = new Set(strictRes.issues.map((i) => i.code));
for (const expected of [
  'FC-02-OVER', 'FC-02-WARN', 'FC-02-HIGHRISE',
  'FC-03-SUM-OVER', 'FC-03-ISOLATED',
  'FC-04-HIGH-FIRE-LOAD', 'FC-01-TYPO', 'FC-01-UNPLACED',
  'FC-06-MISSING-FLOOR', 'FC-06-DRIFT', 'FC-07-DOOR-RATING',
  'FC-08-TEXT-ELLIPSIS', 'FC-08-TEXT-DRIFT', 'FC-08-NO-LEGEND',
  'FC-08-VIEW-TEMPLATE', 'FC-08-BOUNDARY-VIS', 'FC-08-UNTAGGED', 'FC-08-TAG-OVERLAP',
]) {
  assert.ok(strictCodes.has(expected), `預期應檢出規則碼 ${expected}`);
}

const sprinklerRes = evaluateFireSnapshot(syntheticSnapshot, sprinklerRules);
const sprinklerCodes = new Set(sprinklerRes.issues.map((i) => i.code));
assert.ok(!sprinklerCodes.has('FC-02-OVER'), '撒水 3000m² 模式下 1620.5m² 不應觸發 FC-02-OVER');
assert.ok(sprinklerCodes.has('FC-03-SUM-OVER'), 'B 類豎道累計在撒水模式下仍應維持 < 1500m²');

const tmpOut = fs.mkdtempSync(path.join(os.tmpdir(), 'fire-qa-verify-'));
try {
  const { htmlPath, xlsxPath } = exportFireReports(strictRes, tmpOut);
  const html = fs.readFileSync(htmlPath, 'utf8');
  assert.ok(!html.includes('http://') && !html.includes('https://'), 'HTML 報告不可含外部 http/https 參照');
  assert.ok(html.includes('防火區劃法規與圖面 QA 檢核儀表板'));

  // Validate OOXML zip XML files via PowerShell ZipFile + [xml]
  if (process.platform === 'win32') {
    const psCmd = `Add-Type -AssemblyName System.IO.Compression.FileSystem; $z=[System.IO.Compression.ZipFile]::OpenRead('${xlsxPath.replace(/'/g, "''")}'); foreach($e in $z.Entries){ if($e.FullName -match '\\.(xml|rels)$'){ $sr=New-Object System.IO.StreamReader($e.Open()); $x=[xml]$sr.ReadToEnd(); $sr.Close() } }; $z.Dispose(); Write-Output 'XLSX_XML_VALID'`;
    const out = execFileSync('powershell', ['-NoProfile', '-Command', psCmd], { encoding: 'utf8' });
    assert.ok(out.includes('XLSX_XML_VALID'));
  }

  console.log('ALL_NODE_FIRE_AUDIT_VERIFICATIONS_PASSED');
} finally {
  fs.rmSync(tmpOut, { recursive: true, force: true });
}
