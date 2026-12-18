import fs from 'node:fs';
import path from 'node:path';

function escapeHtml(s) {
  return String(s ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

function safeJsonEmbed(obj) {
  return JSON.stringify(obj).replace(/<\//g, '<\\/');
}

export function renderFireHtml(result) {
  const meta = result.meta || {};
  const summary = result.summary || {};
  const embedded = safeJsonEmbed(result);

  const statusLabel = summary.blockerCount > 0
    ? '禁止出圖 (含 BLOCKER)'
    : (summary.warningCount > 0 ? '須設計複核 (WARNING)' : '合規通過 (PASS)');
  const statusClass = summary.blockerCount > 0
    ? 'pill-blocker'
    : (summary.warningCount > 0 ? 'pill-warning' : 'pill-pass');

  return `<!DOCTYPE html>
<html lang="zh-Hant">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>防火區劃法規與圖面 QA 檢核儀表板 — ${escapeHtml(meta.documentTitle || 'RevitProject')}</title>
  <style>
    :root {
      --bg: #f8fafc; --surface: #ffffff; --border: #e2e8f0; --text: #0f172a; --muted: #64748b;
      --primary: #1e293b; --accent: #dc2626;
      --blocker-bg: #fee2e2; --blocker-fg: #991b1b;
      --warning-bg: #fef3c7; --warning-fg: #92400e;
      --info-bg: #dbeafe; --info-fg: #1e40af;
      --pass-bg: #dcfce7; --pass-fg: #166534;
    }
    * { box-sizing: border-box; }
    body { margin: 0; font-family: "Microsoft JhengHei", "Segoe UI", sans-serif; background: var(--bg); color: var(--text); line-height: 1.5; }
    .container { max-width: 1460px; margin: 0 auto; padding: 20px 24px 48px; }
    .header {
      background: linear-gradient(135deg, #111827, #374151); color: #fff; padding: 22px 26px;
      border-radius: 14px; display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 18px;
    }
    .header h1 { margin: 0 0 6px; font-size: 21px; }
    .meta-line { font-size: 13px; color: #cbd5e1; display: flex; flex-wrap: wrap; gap: 14px; }
    .pill { display: inline-block; padding: 4px 10px; border-radius: 999px; font-size: 12px; font-weight: 700; white-space: nowrap; }
    .pill-blocker { background: var(--blocker-bg); color: var(--blocker-fg); }
    .pill-warning { background: var(--warning-bg); color: var(--warning-fg); }
    .pill-info { background: var(--info-bg); color: var(--info-fg); }
    .pill-pass { background: var(--pass-bg); color: var(--pass-fg); }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(185px, 1fr)); gap: 14px; margin: 18px 0; }
    .kpi-card { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; padding: 14px 16px; }
    .kpi-title { font-size: 12px; color: var(--muted); font-weight: 600; }
    .kpi-val { font-size: 24px; font-weight: 800; margin-top: 4px; }
    .kpi-sub { font-size: 12px; color: var(--muted); margin-top: 2px; }
    .tabs { display: flex; gap: 8px; border-bottom: 2px solid var(--border); margin-bottom: 14px; flex-wrap: wrap; }
    .tab-btn { border: none; background: transparent; padding: 10px 16px; font-size: 14px; font-weight: 700; color: var(--muted); cursor: pointer; border-bottom: 3px solid transparent; margin-bottom: -2px; font-family: inherit; }
    .tab-btn.active { color: #b91c1c; border-bottom-color: #b91c1c; }
    .tab-pane { display: none; }
    .tab-pane.active { display: block; }
    .toolbar { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; margin-bottom: 12px; background: var(--surface); padding: 12px 14px; border: 1px solid var(--border); border-radius: 10px; }
    .toolbar input, .toolbar select { padding: 7px 11px; border: 1px solid #cbd5e1; border-radius: 8px; font-size: 13px; font-family: inherit; background: #fff; }
    .toolbar input { min-width: 240px; flex: 1; }
    .table-wrap { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; overflow: auto; max-height: 660px; }
    table { width: 100%; border-collapse: collapse; font-size: 13px; }
    th, td { padding: 9px 12px; border-bottom: 1px solid var(--border); text-align: left; vertical-align: top; }
    th { background: #f1f5f9; position: sticky; top: 0; z-index: 2; font-weight: 700; white-space: nowrap; }
    .mono { font-family: ui-monospace, Consolas, monospace; font-size: 12px; }
    .num { text-align: right; font-family: ui-monospace, Consolas, monospace; }
  </style>
</head>
<body>
<div class="container">
  <div class="header">
    <div>
      <h1>建築防火區劃法規與圖面 QA 檢核儀表板（§79 / §79-1 / §79-2 / §79-3 / §83）</h1>
      <div class="meta-line">
        <span>專案：<strong>${escapeHtml(meta.documentTitle || '-')}</strong></span>
        <span>規則檔：<strong>${escapeHtml(meta.profileName || '-')}</strong></span>
        <span>火區面積方案：<strong>${escapeHtml(meta.fireSchemeName || '-')}</strong></span>
        <span>執照參考方案：<strong>${escapeHtml(meta.referenceSchemeName || '未指定')}</strong></span>
        <span>產出時間：${escapeHtml(meta.generatedAt || '-')}</span>
      </div>
    </div>
    <span class="pill ${statusClass}" style="font-size:14px;padding:8px 16px">${statusLabel}</span>
  </div>

  <div class="kpi-grid">
    <div class="kpi-card"><div class="kpi-title">有效火區總數 / 總面積</div><div class="kpi-val">${summary.totalAreaCount ?? 0}</div><div class="kpi-sub">${Number(summary.totalFireAreaSqm ?? 0).toFixed(2)} m²</div></div>
    <div class="kpi-card"><div class="kpi-title">C 類最大單區面積</div><div class="kpi-val">${Number(summary.cMaxAreaSqm ?? 0).toFixed(1)} m²</div><div class="kpi-sub">§79 上限 ${Number(summary.effectiveCLimitSqm ?? 1500).toFixed(0)} m²</div></div>
    <div class="kpi-card"><div class="kpi-title">B 類豎道最大累計</div><div class="kpi-val">${Number(summary.bMaxCumulativeSqm ?? 0).toFixed(1)} m²</div><div class="kpi-sub">§79-2 上限 &lt; ${Number(summary.verticalShaftLimitSqm ?? 1500).toFixed(0)} m²</div></div>
    <div class="kpi-card"><div class="kpi-title">BLOCKER (禁止出圖)</div><div class="kpi-val" style="color:#dc2626">${summary.blockerCount ?? 0}</div><div class="kpi-sub">須全面排除</div></div>
    <div class="kpi-card"><div class="kpi-title">WARNING (需複核)</div><div class="kpi-val" style="color:#d97706">${summary.warningCount ?? 0}</div><div class="kpi-sub">設計／高層／對帳複核</div></div>
    <div class="kpi-card"><div class="kpi-title">INFO (品質建議)</div><div class="kpi-val" style="color:#2563eb">${summary.infoCount ?? 0}</div><div class="kpi-sub">命名與圖面整潔</div></div>
  </div>

  <div class="tabs">
    <button class="tab-btn active" data-tab="issues">待修正清單 (<span id="issueCnt">0</span>)</button>
    <button class="tab-btn" data-tab="floors">分棟分層面積總表 (${(result.floorSummaries || []).length})</button>
    <button class="tab-btn" data-tab="shafts">垂直豎道跨層累計 (${(result.shaftSummaries || []).length})</button>
    <button class="tab-btn" data-tab="formulas">建照面積計算式清冊 (${(result.formulaItems || []).length})</button>
    <button class="tab-btn" data-tab="recon">執照面積對帳表 (${(result.reconciliations || []).length})</button>
  </div>

  <div id="tab-issues" class="tab-pane active">
    <div class="toolbar">
      <input type="text" id="qSearch" placeholder="搜尋棟別、樓層、編碼 (1C1/B1)、規則碼或法條...">
      <select id="qSev"><option value="">全部等級</option><option value="BLOCKER">BLOCKER</option><option value="WARNING">WARNING</option><option value="INFO">INFO</option></select>
      <select id="qGroup"><option value="">全部檢核群組</option></select>
    </div>
    <div class="table-wrap"><table><thead><tr><th>規則碼</th><th>群組</th><th>等級</th><th>法規依據</th><th>棟別</th><th>樓層</th><th>目標對象</th><th>實測值 / 基準值</th><th>異常說明</th><th>建議處置</th></tr></thead><tbody id="tbIssues"></tbody></table></div>
  </div>

  <div id="tab-floors" class="tab-pane">
    <div class="table-wrap"><table><thead><tr><th>棟別</th><th>樓層</th><th>C 類數 / 面積 (m²)</th><th>C 類最大 (m²)</th><th>A 類數 / 面積 (m²)</th><th>B 類數 / 面積 (m²)</th><th>總面積 (m²)</th><th>本層面積計算式</th><th>狀態</th></tr></thead><tbody id="tbFloors"></tbody></table></div>
  </div>

  <div id="tab-shafts" class="tab-pane">
    <div class="table-wrap"><table><thead><tr><th>棟別</th><th>豎道群組編號</th><th>空間說明</th><th>層數</th><th>涵蓋樓層</th><th>累計面積 (m²)</th><th>法規上限 (m²)</th><th>使用率</th><th>單層孤立</th><th>逐層展開計算式 (§79-2)</th><th>狀態</th></tr></thead><tbody id="tbShafts"></tbody></table></div>
  </div>

  <div id="tab-formulas" class="tab-pane">
    <div class="toolbar">
      <input type="text" id="qFormulaSearch" placeholder="搜尋區劃編碼、空間用途、形狀或計算式...">
      <select id="qFormulaFloor"><option value="">全部樓層</option></select>
      <select id="qFormulaClass"><option value="">全部分類</option><option value="C">C 類</option><option value="A">A 類</option><option value="B">B 類</option></select>
      <button id="btnCopyFormula" type="button" style="padding:7px 14px;border:none;border-radius:8px;background:#0284c7;color:#fff;font-weight:700;cursor:pointer;font-family:inherit">複製純文字計算式</button>
    </div>
    <div class="table-wrap"><table><thead><tr><th>棟別</th><th>樓層</th><th>區劃編碼</th><th>類</th><th>空間用途</th><th>形狀</th><th>幾何詳列計算式 (m)</th><th>算式面積</th><th>實測面積</th><th>差值</th><th>撒水折半計算式</th><th>法規檢討計算式</th><th>狀態</th></tr></thead><tbody id="tbFormulas"></tbody></table></div>
  </div>

  <div id="tab-recon" class="tab-pane">
    <div class="table-wrap"><table><thead><tr><th>樓層</th><th>火區總面積 (m²)</th><th>執照參考面積 (m²)</th><th>面積差 (m²)</th><th>偏差率 (%)</th><th>狀態</th><th>說明</th></tr></thead><tbody id="tbRecon"></tbody></table></div>
  </div>
</div>

<script id="fire-qa-data" type="application/json">${embedded}</script>
<script>
(function() {
  const DATA = JSON.parse(document.getElementById('fire-qa-data').textContent);
  function esc(s) { return String(s ?? '').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;'); }
  function pill(sev) {
    const u = String(sev || '').toUpperCase();
    const c = (u === 'BLOCKER' || u === 'FAIL' || u === '漏層' || u === '超限') ? 'pill-blocker' : ((u === 'WARNING' || u === '差異' || u === '預警') ? 'pill-warning' : ((u === 'PASS' || u === 'OK' || u === '合格') ? 'pill-pass' : 'pill-info'));
    return '<span class="pill ' + c + '">' + esc(sev) + '</span>';
  }
  document.querySelectorAll('.tab-btn').forEach(b => b.addEventListener('click', () => {
    document.querySelectorAll('.tab-btn').forEach(x => x.classList.remove('active'));
    document.querySelectorAll('.tab-pane').forEach(x => x.classList.remove('active'));
    b.classList.add('active');
    document.getElementById('tab-' + b.dataset.tab).classList.add('active');
  }));
  const grpSel = document.getElementById('qGroup');
  [...new Set((DATA.issues || []).map(x => x.group))].sort().forEach(g => {
    const o = document.createElement('option'); o.value = g; o.textContent = g; grpSel.appendChild(o);
  });
  function drawIssues() {
    const q = document.getElementById('qSearch').value.trim().toLowerCase();
    const s = document.getElementById('qSev').value;
    const g = grpSel.value;
    const list = (DATA.issues || []).filter(i => {
      if (s && i.severity !== s) return false;
      if (g && i.group !== g) return false;
      if (q) {
        const h = [i.code, i.group, i.codeArticle, i.building, i.level, i.targetName, i.message].join(' ').toLowerCase();
        if (!h.includes(q)) return false;
      }
      return true;
    });
    document.getElementById('issueCnt').textContent = list.length;
    document.getElementById('tbIssues').innerHTML = list.map(i => '<tr>' +
      '<td class="mono">' + esc(i.code) + '</td><td class="mono">' + esc(i.group) + '</td><td>' + pill(i.severity) + '</td>' +
      '<td>' + esc(i.codeArticle) + '</td><td>' + esc(i.building) + '</td><td class="mono">' + esc(i.level) + '</td>' +
      '<td class="mono"><strong>' + esc(i.targetName) + '</strong></td>' +
      '<td class="mono">' + esc(i.measuredValue) + ' / ' + esc(i.limitValue) + '</td>' +
      '<td>' + esc(i.message) + '</td><td>' + esc(i.suggestion) + '</td></tr>').join('');
  }
  document.getElementById('qSearch').addEventListener('input', drawIssues);
  document.getElementById('qSev').addEventListener('change', drawIssues);
  grpSel.addEventListener('change', drawIssues);
  drawIssues();

  document.getElementById('tbFloors').innerHTML = (DATA.floorSummaries || []).map(f => '<tr>' +
    '<td>' + esc(f.building) + '</td><td class="mono"><strong>' + esc(f.level) + '</strong></td>' +
    '<td class="num">' + f.cCount + ' 區 / ' + f.cAreaSqm.toFixed(2) + '</td>' +
    '<td class="num">' + f.cMaxAreaSqm.toFixed(2) + '</td>' +
    '<td class="num">' + f.aCount + ' 區 / ' + f.aAreaSqm.toFixed(2) + '</td>' +
    '<td class="num">' + f.bCount + ' 區 / ' + f.bAreaSqm.toFixed(2) + '</td>' +
    '<td class="num"><strong>' + f.totalAreaSqm.toFixed(2) + '</strong></td>' +
    '<td class="mono">' + esc(f.calculationFormula || '') + '</td>' +
    '<td>' + pill(f.status) + '</td></tr>').join('');

  document.getElementById('tbShafts').innerHTML = (DATA.shaftSummaries || []).map(s => '<tr>' +
    '<td>' + esc(s.building) + '</td><td class="mono"><strong>' + esc(s.shaftGroup) + '</strong></td>' +
    '<td>' + esc(s.spaceDescription || '-') + '</td>' +
    '<td class="num">' + s.levelCount + '</td><td>' + esc(s.levelsText) + '</td>' +
    '<td class="num"><strong>' + s.cumulativeAreaSqm.toFixed(2) + '</strong></td>' +
    '<td class="num">' + s.limitSqm.toFixed(0) + '</td><td class="num">' + s.utilizationPct.toFixed(1) + '%</td>' +
    '<td>' + (s.isIsolatedSingleFloor ? '是' : '否') + '</td>' +
    '<td class="mono">' + esc(s.detailedFormula || s.compactFormula || '') + '</td>' +
    '<td>' + pill(s.status) + '</td></tr>').join('');

  const fFloorSel = document.getElementById('qFormulaFloor');
  [...new Set((DATA.formulaItems || []).map(x => x.level))].forEach(lv => {
    const o = document.createElement('option'); o.value = lv; o.textContent = lv; fFloorSel.appendChild(o);
  });
  function drawFormulas() {
    const q = document.getElementById('qFormulaSearch').value.trim().toLowerCase();
    const fl = fFloorSel.value;
    const cl = document.getElementById('qFormulaClass').value;
    const list = (DATA.formulaItems || []).filter(f => {
      if (fl && f.level !== fl) return false;
      if (cl && f.classCode !== cl) return false;
      if (q) {
        const h = [f.building, f.level, f.name, f.comments, f.shapeType, f.geometricFormula, f.regulatoryFormula].join(' ').toLowerCase();
        if (!h.includes(q)) return false;
      }
      return true;
    });
    document.getElementById('tbFormulas').innerHTML = list.map(f => '<tr>' +
      '<td>' + esc(f.building) + '</td><td class="mono"><strong>' + esc(f.level) + '</strong></td>' +
      '<td class="mono"><strong>' + esc(f.name) + '</strong></td><td class="mono">' + esc(f.classCode) + '</td>' +
      '<td>' + esc(f.comments || '-') + '</td><td>' + esc(f.shapeType) + '</td>' +
      '<td class="mono">' + esc(f.geometricFormula) + '</td>' +
      '<td class="num">' + Number(f.formulaAreaSqm || 0).toFixed(2) + '</td>' +
      '<td class="num"><strong>' + Number(f.modelAreaSqm || 0).toFixed(2) + '</strong></td>' +
      '<td class="num">' + Number(f.deltaSqm || 0).toFixed(3) + '</td>' +
      '<td class="mono">' + esc(f.sprinklerFormula || '') + '</td>' +
      '<td class="mono">' + esc(f.regulatoryFormula || '') + '</td>' +
      '<td>' + pill(f.status) + '</td></tr>').join('');
  }
  document.getElementById('qFormulaSearch').addEventListener('input', drawFormulas);
  fFloorSel.addEventListener('change', drawFormulas);
  document.getElementById('qFormulaClass').addEventListener('change', drawFormulas);
  drawFormulas();

  document.getElementById('btnCopyFormula').addEventListener('click', () => {
    const txt = DATA.permitFormulaReportText || '';
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(txt).then(() => alert('已複製全案建照面積計算式總表！'));
    } else {
      const ta = document.createElement('textarea'); ta.value = txt; document.body.appendChild(ta); ta.select(); document.execCommand('copy'); document.body.removeChild(ta);
      alert('已複製全案建照面積計算式總表！');
    }
  });

  document.getElementById('tbRecon').innerHTML = (DATA.reconciliations || []).map(r => '<tr>' +
    '<td class="mono"><strong>' + esc(r.level) + '</strong></td>' +
    '<td class="num">' + r.fireAreaSqm.toFixed(2) + '</td><td class="num">' + r.referenceAreaSqm.toFixed(2) + '</td>' +
    '<td class="num">' + r.diffSqm.toFixed(2) + '</td><td class="num">' + r.diffPercent.toFixed(2) + '%</td>' +
    '<td>' + pill(r.status) + '</td><td>' + esc(r.notes) + '</td></tr>').join('');
})();
</script>
</body>
</html>`;
}

export function writeFireHtml(result, filePath) {
  fs.mkdirSync(path.dirname(filePath), { recursive: true });
  fs.writeFileSync(filePath, renderFireHtml(result), 'utf8');
}
