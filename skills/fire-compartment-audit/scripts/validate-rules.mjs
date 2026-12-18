#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));

function toRegex(patternStr) {
  if (!patternStr) return null;
  let flags = '';
  let src = String(patternStr);
  if (src.startsWith('(?i)')) {
    flags = 'i';
    src = src.slice(4);
  }
  return new RegExp(src, flags);
}

function assertPositiveNumber(errors, fieldPath, val) {
  if (typeof val !== 'number' || Number.isNaN(val) || val <= 0) {
    errors.push(`${fieldPath} 必須為大於 0 的數字（目前為 ${JSON.stringify(val)}）`);
  }
}

function assertRatioNumber(errors, fieldPath, val) {
  if (typeof val !== 'number' || Number.isNaN(val) || val <= 0 || val > 1) {
    errors.push(`${fieldPath} 必須位於 (0, 1] 區間（目前為 ${JSON.stringify(val)}）`);
  }
}

function assertRegexField(errors, fieldPath, val, required = false) {
  if (val === undefined || val === null || val === '') {
    if (required) errors.push(`缺少必填正規表達式欄位 ${fieldPath}`);
    return;
  }
  try {
    toRegex(val);
  } catch (err) {
    errors.push(`${fieldPath} 正規表達式語法錯誤 (${err.message}): ${val}`);
  }
}

function assertNonEmptyStringArray(errors, fieldPath, arr) {
  if (!Array.isArray(arr) || arr.length === 0) {
    errors.push(`${fieldPath} 必須為非空字串陣列`);
    return;
  }
  arr.forEach((item, idx) => {
    if (typeof item !== 'string' || !item.trim()) {
      errors.push(`${fieldPath}[${idx}] 必須為非空字串`);
    }
  });
}

function validateFireCompartmentProfile(obj) {
  const errors = [];
  const requiredKeys = [
    'profileName',
    'areaSchemeNamePatterns',
    'referenceAreaSchemePatterns',
    'parameterAliases',
    'generalLimitSqm',
    'warnRatio',
    'sprinklerMultiplier',
    'highRiseRules',
    'verticalShaftMaxCumulativeSqm',
    'verticalShaftWarnRatio',
    'reconciliation',
    'classDefinitions',
    'fireDoorCheck',
    'drawingStandards',
  ];
  for (const k of requiredKeys) {
    if (obj[k] === undefined) errors.push(`缺少必要欄位: ${k}`);
  }

  if (Array.isArray(obj.areaSchemeNamePatterns)) {
    obj.areaSchemeNamePatterns.forEach((p, idx) =>
      assertRegexField(errors, `areaSchemeNamePatterns[${idx}]`, p, true));
  } else {
    errors.push('areaSchemeNamePatterns 必須為陣列');
  }

  if (Array.isArray(obj.referenceAreaSchemePatterns)) {
    obj.referenceAreaSchemePatterns.forEach((p, idx) =>
      assertRegexField(errors, `referenceAreaSchemePatterns[${idx}]`, p, true));
  }

  if (obj.parameterAliases && typeof obj.parameterAliases === 'object') {
    assertNonEmptyStringArray(errors, 'parameterAliases.compartmentType', obj.parameterAliases.compartmentType);
    assertNonEmptyStringArray(errors, 'parameterAliases.building', obj.parameterAliases.building);
    assertNonEmptyStringArray(errors, 'parameterAliases.shaftGroup', obj.parameterAliases.shaftGroup);
  }

  assertPositiveNumber(errors, 'generalLimitSqm', obj.generalLimitSqm);
  assertRatioNumber(errors, 'warnRatio', obj.warnRatio);
  assertPositiveNumber(errors, 'sprinklerMultiplier', obj.sprinklerMultiplier);
  assertPositiveNumber(errors, 'verticalShaftMaxCumulativeSqm', obj.verticalShaftMaxCumulativeSqm);
  assertRatioNumber(errors, 'verticalShaftWarnRatio', obj.verticalShaftWarnRatio);

  if (obj.highRiseRules) {
    assertPositiveNumber(errors, 'highRiseRules.floorThreshold', obj.highRiseRules.floorThreshold);
    assertPositiveNumber(errors, 'highRiseRules.limitUnfinishedSqm', obj.highRiseRules.limitUnfinishedSqm);
    assertPositiveNumber(errors, 'highRiseRules.limitFlameRetardantSqm', obj.highRiseRules.limitFlameRetardantSqm);
    assertPositiveNumber(errors, 'highRiseRules.limitNonCombustibleSqm', obj.highRiseRules.limitNonCombustibleSqm);
    if (obj.highRiseRules.occupancyGroup !== undefined && !['general', 'H-2'].includes(obj.highRiseRules.occupancyGroup)) {
      errors.push(`highRiseRules.occupancyGroup 必須為 "general" 或 "H-2"（目前為 ${JSON.stringify(obj.highRiseRules.occupancyGroup)}）`);
    }
    if (obj.highRiseRules.finishGrade !== undefined && !['general', 'nonCombustibleAbove120cm', 'nonCombustibleAll'].includes(obj.highRiseRules.finishGrade)) {
      errors.push(`highRiseRules.finishGrade 必須為 "general"、"nonCombustibleAbove120cm" 或 "nonCombustibleAll"（目前為 ${JSON.stringify(obj.highRiseRules.finishGrade)}）`);
    }
    if (obj.highRiseRules.limitH2UnfinishedSqm !== undefined) {
      assertPositiveNumber(errors, 'highRiseRules.limitH2UnfinishedSqm', obj.highRiseRules.limitH2UnfinishedSqm);
    }
    if (obj.highRiseRules.limitH2FlameRetardantSqm !== undefined) {
      assertPositiveNumber(errors, 'highRiseRules.limitH2FlameRetardantSqm', obj.highRiseRules.limitH2FlameRetardantSqm);
    }
  }

  if (obj.kitchenKeywords !== undefined) {
    assertNonEmptyStringArray(errors, 'kitchenKeywords', obj.kitchenKeywords);
  }

  if (obj.reconciliation) {
    assertPositiveNumber(errors, 'reconciliation.maxAreaDiffSqm', obj.reconciliation.maxAreaDiffSqm);
    assertPositiveNumber(errors, 'reconciliation.maxAreaDiffPercent', obj.reconciliation.maxAreaDiffPercent);
    assertPositiveNumber(errors, 'reconciliation.minRefFloorAreaSqm', obj.reconciliation.minRefFloorAreaSqm);
  }

  if (obj.classDefinitions && typeof obj.classDefinitions === 'object') {
    for (const cls of ['C', 'A', 'B']) {
      const def = obj.classDefinitions[cls];
      if (!def) {
        errors.push(`classDefinitions 缺少標準分類 ${cls}`);
        continue;
      }
      if (!def.canonicalName || typeof def.canonicalName !== 'string') {
        errors.push(`classDefinitions.${cls}.canonicalName 不可為空`);
      }
      assertNonEmptyStringArray(errors, `classDefinitions.${cls}.aliases`, def.aliases);
      assertNonEmptyStringArray(errors, `classDefinitions.${cls}.fillPatternNames`, def.fillPatternNames);
      assertRegexField(errors, `classDefinitions.${cls}.namingPattern`, def.namingPattern, true);
      if (!Array.isArray(def.rgb) || def.rgb.length !== 3 ||
          def.rgb.some((v) => !Number.isInteger(v) || v < 0 || v > 255)) {
        errors.push(`classDefinitions.${cls}.rgb 必須為 3 個 0~255 整數陣列`);
      }
    }
  }

  if (obj.fireDoorCheck) {
    assertRegexField(errors, 'fireDoorCheck.fireNamePattern', obj.fireDoorCheck.fireNamePattern, true);
    assertRegexField(errors, 'fireDoorCheck.validRatingPattern', obj.fireDoorCheck.validRatingPattern, true);
    if (obj.fireDoorCheck.smokeLocationPattern !== undefined) {
      assertRegexField(errors, 'fireDoorCheck.smokeLocationPattern', obj.fireDoorCheck.smokeLocationPattern, false);
    }
    if (obj.fireDoorCheck.smokeRatingPattern !== undefined) {
      assertRegexField(errors, 'fireDoorCheck.smokeRatingPattern', obj.fireDoorCheck.smokeRatingPattern, false);
    }
  }

  if (obj.drawingStandards) {
    assertPositiveNumber(errors, 'drawingStandards.maxAreaNameLength', obj.drawingStandards.maxAreaNameLength);
    assertPositiveNumber(errors, 'drawingStandards.tagOverlapThresholdSheetMm', obj.drawingStandards.tagOverlapThresholdSheetMm);
    assertPositiveNumber(errors, 'drawingStandards.textNoteSyncToleranceSqm', obj.drawingStandards.textNoteSyncToleranceSqm);
    if (Array.isArray(obj.drawingStandards.expectedViewTemplatePatterns)) {
      obj.drawingStandards.expectedViewTemplatePatterns.forEach((p, idx) =>
        assertRegexField(errors, `drawingStandards.expectedViewTemplatePatterns[${idx}]`, p, true));
    }
    if (Array.isArray(obj.drawingStandards.expectedLegendNamePatterns)) {
      obj.drawingStandards.expectedLegendNamePatterns.forEach((p, idx) =>
        assertRegexField(errors, `drawingStandards.expectedLegendNamePatterns[${idx}]`, p, true));
    }
  }

  if (obj.formulaStandards) {
    const fsCfg = obj.formulaStandards;
    if (fsCfg.decimals !== undefined && (!Number.isInteger(fsCfg.decimals) || fsCfg.decimals < 0 || fsCfg.decimals > 6)) {
      errors.push(`formulaStandards.decimals 必須為 0~6 整數（目前為 ${JSON.stringify(fsCfg.decimals)}）`);
    }
    if (fsCfg.angleToleranceDeg !== undefined) {
      assertPositiveNumber(errors, 'formulaStandards.angleToleranceDeg', fsCfg.angleToleranceDeg);
    }
    if (fsCfg.areaToleranceSqm !== undefined) {
      assertPositiveNumber(errors, 'formulaStandards.areaToleranceSqm', fsCfg.areaToleranceSqm);
    }
    if (fsCfg.defaultFormulaStyle !== undefined && !['permit_detailed', 'a008_compact'].includes(fsCfg.defaultFormulaStyle)) {
      errors.push(`formulaStandards.defaultFormulaStyle 必須為 "permit_detailed" 或 "a008_compact"（目前為 ${JSON.stringify(fsCfg.defaultFormulaStyle)}）`);
    }
  }

  return { schema: 'fire-compartment-qa', errors };
}

function validateFile(filePath) {
  let obj;
  try {
    const raw = fs.readFileSync(filePath, 'utf8').replace(/^\uFEFF/, '');
    obj = JSON.parse(raw);
  } catch (err) {
    return { file: filePath, schema: 'unknown', ok: false, errors: [`JSON 解析失敗: ${err.message}`] };
  }

  const { schema, errors } = validateFireCompartmentProfile(obj);
  return {
    file: filePath,
    profileName: obj.profileName || '-',
    schema,
    ok: errors.length === 0,
    errors,
  };
}

function main() {
  const args = process.argv.slice(2);
  let targets = [];
  if (args.length > 0) {
    targets = args.map((p) => path.resolve(p));
  } else {
    const skillRulesDir = path.join(__dirname, '..', 'rules');
    const distRulesDir = path.resolve(__dirname, '..', '..', '..', 'revit-addin', 'dist', 'rules');
    for (const dir of [skillRulesDir, distRulesDir]) {
      if (fs.existsSync(dir)) {
        const files = fs.readdirSync(dir)
          .filter((f) => f.endsWith('.json'))
          .sort()
          .map((f) => path.join(dir, f));
        targets.push(...files);
      }
    }
  }

  if (targets.length === 0) {
    console.error('找不到任何規則 JSON 檔案。');
    process.exit(1);
  }

  let allOk = true;
  for (const t of targets) {
    const res = validateFile(t);
    const shortPath = path.relative(path.resolve(__dirname, '..', '..', '..'), res.file) || path.basename(res.file);
    if (res.ok) {
      console.log(`PASS | ${shortPath} | ${res.schema} | ${res.profileName}`);
    } else {
      allOk = false;
      console.error(`FAIL | ${shortPath} | ${res.schema}`);
      for (const e of res.errors) console.error(`  - ${e}`);
    }
  }

  if (!allOk) process.exit(1);
  console.log(`\n全部 ${targets.length} 個防火區劃規則檔驗證通過。`);
}

main();
