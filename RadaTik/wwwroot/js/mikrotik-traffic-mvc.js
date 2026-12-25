/* global signalR, Chart, $, RadatikTime */
(function () {
  /* ~3 min history: 180s / poll interval (default 0.5s → 360 points) */
  var MAX_CHART_POINTS = 360
  var LIVE_MAX_POINTS = MAX_CHART_POINTS
  var DAMASCUS_TZ = 'Asia/Damascus'
  function damascusFormat(value, options) {
    if (typeof RadatikTime !== 'undefined' && RadatikTime && typeof RadatikTime.format === 'function') {
      return RadatikTime.format(value, options)
    }
    var d = value instanceof Date ? value : new Date(value)
    if (Number.isNaN(d.getTime())) return ''
    var opts = Object.assign({ timeZone: DAMASCUS_TZ, hour12: false }, options || {})
    try {
      return new Intl.DateTimeFormat('en-GB', opts).format(d)
    } catch (e) {
      return d.toISOString()
    }
  }
  function damascusTimeLabel(value) {
    return damascusFormat(value, {
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit'
    })
  }
  function damascusDateTimeLabel(value) {
    return damascusFormat(value, {
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit'
    })
  }
  function damascusShortLabel(value) {
    return damascusFormat(value, {
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit'
    })
  }
  function setLiveWindowSeconds(seconds) {
    var sec = Number(seconds) || 180
    // Default poll ≈ 1.5s; keep labeled live window close to wall-clock time.
    LIVE_MAX_POINTS = Math.max(40, Math.min(2400, Math.round(sec / 1.5)))
    MAX_CHART_POINTS = LIVE_MAX_POINTS
  }
  function formatBps(bps) {
    if (typeof bps !== 'number' || !isFinite(bps) || bps < 0) return '—'
    if (bps < 1000) return Math.round(bps) + ' bps'
    if (bps < 1e6) return (bps / 1e3).toFixed(1) + ' Kbps'
    if (bps < 1e9) return (bps / 1e6).toFixed(2) + ' Mbps'
    return (bps / 1e9).toFixed(2) + ' Gbps'
  }
  function isLikelyPppoeRow(row) {
    // Subscriber sessions only — never treat the router's pppoe-out WAN as dynamic PPPoE.
    return isSubscriberIface(row)
  }
  function isSubscriberIface(row) {
    var type = String((row && row.type) || '').toLowerCase()
    var name = String((row && (row.name || row.interfaceName)) || '').toLowerCase()
    if (name.indexOf('<pppoe-') >= 0 || type.indexOf('pppoe-in') >= 0) return true
    if (type.indexOf('pppoe-out') >= 0 || name.indexOf('pppoe-out') >= 0) return false
    return name.indexOf('pppoe-') === 0
  }
  function ifaceKindOf(row) {
    if (isSubscriberIface(row)) return 'subscriber'
    var type = String((row && row.type) || '').toLowerCase()
    var name = String((row && (row.name || row.interfaceName)) || '').toLowerCase()
    if (type === 'ether' || type === 'wlan' || type === 'wifi' || type === 'lte' || type.indexOf('sfp') >= 0) return 'port'
    if (/^(ether|sfp|wlan|wifi|lte)/.test(name)) return 'port'
    return 'interface'
  }
  function currentIfaceKind() {
    var bar = document.getElementById('traffic-iface-kinds')
    if (!bar) return ''
    var active = bar.querySelector('.tm-kind-btn.is-active')
    return active ? active.getAttribute('data-iface-kind') || 'port' : 'port'
  }
  function syncKindChrome() {
    var kind = currentIfaceKind()
    if (!kind) return
    var allWrap = document.getElementById('traffic-source-all')
    if (allWrap) allWrap.classList.toggle('d-none', kind === 'subscriber')
    var search = document.getElementById('traffic-chart-iface-search')
    if (search) {
      search.placeholder = kind === 'subscriber'
        ? 'بحث باسم المشترك'
        : kind === 'interface'
          ? 'بحث في الواجهات'
          : 'بحث في المنافذ'
    }
    var hint = document.getElementById('traffic-kind-hint')
    if (!hint) return
    if (kind === 'interface') {
      hint.textContent = 'الجسور و VLAN والأنفاق. الرقم بجانب الاسم هو الاستقبال / الإرسال الآن.'
    } else if (kind === 'subscriber') {
      hint.textContent = 'كل سطر مشترك، والأسرع أولاً. ابحث بالاسم ثم حدده ليُرسم على المخطط.'
    } else {
      hint.textContent = 'منافذ الأجهزة مثل ether و sfp. الرقم بجانب الاسم هو الاستقبال / الإرسال الآن.'
    }
  }
  function localInputToUtcIso(value) {
    if (!value) return ''
    var d = new Date(value)
    if (!isFinite(d.getTime())) return ''
    return d.toISOString()
  }
  function buildPeriodQuery(period, fromEl, toEl) {
    var p = String(period || 'month')
    if (p === 'custom') {
      var fromIso = localInputToUtcIso(fromEl && fromEl.value)
      var toIso = localInputToUtcIso(toEl && toEl.value)
      var qs = 'period=custom'
      if (fromIso) qs += '&fromUtc=' + encodeURIComponent(fromIso)
      if (toIso) qs += '&toUtc=' + encodeURIComponent(toIso)
      return qs
    }
    return 'period=' + encodeURIComponent(p)
  }
  function periodLabelAr(key) {
    var map = {
      '1m': 'دقيقة',
      '15m': '15 دقيقة',
      '30m': '30 دقيقة',
      '1h': 'ساعة',
      '12h': '12 ساعة',
      day: 'يوم',
      week: 'أسبوع',
      month: 'شهر',
      custom: 'نطاق مخصص'
    }
    return map[key] || 'يوم'
  }
  function formatBytes(n) {
    if (typeof n !== 'number' || !isFinite(n) || n < 0) return '—'
    var gb = n / (1024 * 1024 * 1024)
    return gb.toFixed(3) + ' GB'
  }
  function formatPackets(n) {
    if (typeof n !== 'number' || !isFinite(n) || n < 0) return '—'
    return Math.round(n).toLocaleString() + ' pkt'
  }
  function formatMbDelta(n) {
    if (typeof n !== 'number' || !isFinite(n) || n < 0) return '—'
    if (n >= 1024) return (n / 1024).toFixed(2) + ' GB'
    if (n >= 1) return n.toFixed(2) + ' MB'
    return Math.max(0, Math.round(n * 1024)) + ' KB'
  }
  function formatPacketDelta(thousands) {
    if (typeof thousands !== 'number' || !isFinite(thousands) || thousands < 0) return '—'
    if (thousands >= 1000) return (thousands / 1000).toFixed(2) + ' مليون حزمة'
    if (thousands >= 1) return thousands.toFixed(1) + ' ألف حزمة'
    return Math.round(thousands * 1000).toLocaleString() + ' حزمة'
  }
  function escapeHtml(s) {
    if (!s) return ''
    return String(s)
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
  }
  function escapeAttr(s) {
    return String(s).replace(/&/g, '&amp;').replace(/"/g, '&quot;')
  }
  function hubUrl() {
    return window.location.origin + '/hubs/traffic'
  }
  function getSelectedMetas(selectEl) {
    if (!selectEl || !selectEl.options) return []
    var out = []
    for (var i = 0; i < selectEl.options.length; i++) {
      var opt = selectEl.options[i]
      if (!opt || !opt.selected) continue
      var id = parseInt(opt.value, 10)
      var networkId = parseInt(opt.getAttribute('data-network'), 10)
      if (!id || !networkId) continue
      out.push({
        id: id,
        networkId: networkId,
        serverName: String(opt.getAttribute('data-server-name') || opt.textContent || '').trim(),
      })
    }
    return out
  }
  /** @typedef {{ type: 'all' }} SourceAll */
  /** @typedef {{ type: 'names', names: string[] }} SourceNames */
  function aggregateSelectedInterfaces(interfaces, sourceSpec) {
    var out = { rxBps: 0, txBps: 0, rxBytes: 0, txBytes: 0, rxPackets: 0, txPackets: 0 }
    if (!interfaces || !interfaces.length || !sourceSpec) return out
    var nameSet = null
    if (sourceSpec.type === 'names' && sourceSpec.names && sourceSpec.names.length) {
      nameSet = {}
      for (var n = 0; n < sourceSpec.names.length; n++) {
        var rawName = String(sourceSpec.names[n] || '')
        if (!rawName) continue
        nameSet[rawName] = true
        nameSet[rawName.toLowerCase()] = true
        var sep = rawName.indexOf('::')
        if (sep > 0) {
          var bare = rawName.slice(sep + 2)
          nameSet[bare] = true
          nameSet[bare.toLowerCase()] = true
        }
      }
    }
    for (var i = 0; i < interfaces.length; i++) {
      var row = interfaces[i]
      if (!row) continue
      var itemKey = String(row.sourceKey || row.name || '')
      var ifaceName = String(row.name || '')
      var included =
        sourceSpec.type === 'all' ||
        (nameSet &&
          (nameSet[itemKey] ||
            nameSet[itemKey.toLowerCase()] ||
            nameSet[ifaceName] ||
            nameSet[ifaceName.toLowerCase()]))
      if (!included) continue
      if (sourceSpec.type === 'all') {
        // Skip subscriber sessions and bridge members so ether+bridge do not double-count.
        if (isSubscriberIface(row)) continue
        if (row.memberOfBridge) continue
      }
      out.rxBps += row.rxBps || 0
      out.txBps += row.txBps || 0
      out.rxBytes += row.rxBytes || 0
      out.txBytes += row.txBytes || 0
      out.rxPackets += row.rxPackets || 0
      out.txPackets += row.txPackets || 0
    }
    return out
  }
  function isChartSourceReady(spec) {
    if (!spec) return false
    if (spec.type === 'all') return true
    return spec.type === 'names' && spec.names.length > 0
  }
  function getSourceSpecFromUI(allEl, listEl) {
    if (!allEl || !listEl) return null
    if (allEl.checked) return { type: 'all' }
    var names = []
    var boxes = listEl.querySelectorAll('input[type="checkbox"][data-iface]')
    for (var i = 0; i < boxes.length; i++) {
      if (boxes[i].checked) names.push(boxes[i].getAttribute('data-iface'))
    }
    if (!names.length) return null
    return { type: 'names', names: names }
  }
  function refreshIfaceCheckboxes(allEl, listEl, hintEl, interfaces, preserved) {
    var prevAll = preserved && preserved.all
    var prevNames = preserved && preserved.names ? preserved.names.slice() : []
    if (hintEl) hintEl.classList.add('d-none')
    var keptScroll = listEl.scrollTop || 0
    listEl.innerHTML = ''
    var entries = (interfaces || [])
      .map(function (r) {
        return {
          key: String(r.sourceKey || ''),
          label: String(r.displayName || r.name || ''),
          name: String(r.name || ''),
          type: String(r.type || ''),
          running: !!r.running,
          isBridge: !!r.isBridge,
          memberOfBridge: r.memberOfBridge || '',
          pppoe: isSubscriberIface(r),
          kind: ifaceKindOf(r),
          rxBps: r.rxBps || 0,
          txBps: r.txBps || 0,
        }
      })
      .filter(function (x) { return x.key && x.label })
    var kindOrder = { port: 0, interface: 1, subscriber: 2 }
    entries.sort(function (a, b) {
      if (a.kind !== b.kind) return (kindOrder[a.kind] || 0) - (kindOrder[b.kind] || 0)
      if (a.kind === 'subscriber') {
        return (b.rxBps + b.txBps) - (a.rxBps + a.txBps)
      }
      return a.label.localeCompare(b.label, undefined, { numeric: true, sensitivity: 'base' })
    })
    var kindCounts = { port: 0, interface: 0, subscriber: 0 }
    for (var c = 0; c < entries.length; c++) {
      if (kindCounts[entries[c].kind] != null) kindCounts[entries[c].kind]++
    }
    var countNodes = document.querySelectorAll('[data-kind-count]')
    for (var cn = 0; cn < countNodes.length; cn++) {
      var countKey = countNodes[cn].getAttribute('data-kind-count')
      countNodes[cn].textContent = String(kindCounts[countKey] || 0)
    }
    if (!entries.length) {
      listEl.innerHTML =
        '<div class="text-muted py-1">' +
        (!interfaces || !interfaces.length ? 'لا توجد واجهات في هذه اللقطة.' : '') +
        '</div>'
      if (hintEl) hintEl.classList.remove('d-none')
      allEl.checked = false
      allEl.disabled = true
      return
    }
    allEl.disabled = false
    if (prevAll) allEl.checked = true
    for (var i = 0; i < entries.length; i++) {
      var nm = entries[i]
      var id = 'traffic-iface-cb-' + i
      var checked = prevAll ? false : prevNames.indexOf(nm.key) >= 0
      var row = document.createElement('label')
      row.className = 'tm-iface-item' + (nm.pppoe ? ' is-pppoe' : '')
      row.setAttribute('for', id)
      row.setAttribute('data-kind', nm.kind)
      var meta = []
      if (!nm.running) meta.push('متوقف')
      if (nm.kind === 'interface' && nm.type) meta.push(nm.type)
      if (nm.memberOfBridge) meta.push(nm.memberOfBridge)
      var rate = ''
      if ((nm.rxBps || 0) > 0 || (nm.txBps || 0) > 0) {
        rate = formatBps(nm.rxBps) + ' / ' + formatBps(nm.txBps)
      }
      row.innerHTML =
        '<input class="form-check-input mt-0" type="checkbox" id="' +
        escapeAttr(id) +
        '" data-iface="' +
        escapeAttr(nm.key) +
        '"' +
        (checked ? ' checked' : '') +
        ' />' +
        '<span class="tm-iface-meta">' +
        '<span class="tm-iface-name">' + escapeHtml(nm.label) + '</span>' +
        (meta.length ? '<span class="tm-iface-sub">' + escapeHtml(meta.join(' · ')) + '</span>' : '') +
        '</span>' +
        (rate ? '<span class="tm-iface-rate" title="استقبال / إرسال">' + escapeHtml(rate) + '</span>' : '')
      listEl.appendChild(row)
    }
    listEl.scrollTop = keptScroll
    syncKindChrome()
    applyIfaceSearchFilter()
  }
  function applyIfaceSearchFilter() {
    var listEl = document.getElementById('traffic-chart-iface-list')
    if (!listEl) return
    var searchEl = document.getElementById('traffic-chart-iface-search')
    var term = searchEl ? String(searchEl.value || '').trim().toLowerCase() : ''
    var kind = currentIfaceKind()
    var rows = listEl.querySelectorAll('.tm-iface-item, .form-check')
    var visibleCount = 0
    for (var i = 0; i < rows.length; i++) {
      var text = String(rows[i].textContent || '').toLowerCase()
      var rowKind = rows[i].getAttribute('data-kind')
      var kindOk = !kind || !rowKind || rowKind === kind
      var visible = kindOk && (!term || text.indexOf(term) >= 0)
      rows[i].style.display = visible ? '' : 'none'
      if (visible) visibleCount++
    }
    var emptyEl = listEl.querySelector('.tm-iface-empty')
    if (!emptyEl) {
      emptyEl = document.createElement('div')
      emptyEl.className = 'tm-iface-empty text-muted py-1'
      listEl.appendChild(emptyEl)
    }
    if (visibleCount === 0 && (term || kind)) {
      emptyEl.textContent = term
        ? 'لا توجد نتائج مطابقة.'
        : kind === 'subscriber'
          ? 'لا توجد جلسات متصلة حالياً على الأبراج المحددة.'
          : kind === 'interface'
            ? 'لا توجد واجهات منطقية في هذه اللقطة.'
            : 'لا توجد منافذ في هذه اللقطة.'
      emptyEl.style.display = ''
    } else {
      emptyEl.style.display = 'none'
    }
  }
  function setIfaceListEnabled(listEl, enabled) {
    if (!listEl) return
    listEl.classList.toggle('tm-disabled', !enabled)
  }
  function chartTheme() {
    var dark =
      document.documentElement.getAttribute('data-bs-theme') === 'dark' ||
      document.documentElement.getAttribute('data-theme') === 'dark'
    return {
      dark: dark,
      tick: dark ? 'rgba(226, 232, 240, 0.72)' : 'rgba(71, 85, 105, 0.9)',
      grid: dark ? 'rgba(148, 163, 184, 0.14)' : 'rgba(148, 163, 184, 0.22)',
      border: dark ? 'rgba(148, 163, 184, 0.22)' : 'rgba(148, 163, 184, 0.35)',
      tooltipBg: dark ? 'rgba(15, 23, 42, 0.94)' : 'rgba(15, 23, 42, 0.9)',
      tooltipTitle: '#f8fafc',
      tooltipBody: '#e2e8f0',
    }
  }
  function baseChartOptions(yAxisTitle, tooltipFormatter) {
    var theme = chartTheme()
    return {
      responsive: true,
      maintainAspectRatio: false,
      animation: false,
      layout: { padding: { top: 4, right: 8, bottom: 0, left: 2 } },
      interaction: { mode: 'index', intersect: false },
      plugins: {
        legend: {
          display: true,
          position: 'top',
          align: 'end',
          labels: {
            boxWidth: 10,
            boxHeight: 10,
            usePointStyle: true,
            pointStyle: 'circle',
            padding: 12,
            color: theme.tick,
            font: { size: 11, weight: '600' },
          },
        },
        tooltip: {
          backgroundColor: theme.tooltipBg,
          titleColor: theme.tooltipTitle,
          bodyColor: theme.tooltipBody,
          borderColor: theme.border,
          borderWidth: 1,
          padding: 10,
          displayColors: true,
          callbacks: {
            label: function (ctx) {
              var v = typeof ctx.parsed.y === 'number' ? ctx.parsed.y : 0
              var chartFmt = ctx.chart && ctx.chart.$tmTooltipFormatter
              var rendered =
                typeof chartFmt === 'function'
                  ? chartFmt(v)
                  : typeof tooltipFormatter === 'function'
                    ? tooltipFormatter(v)
                    : v
              return (ctx.dataset.label || '') + ': ' + rendered
            },
          },
        },
      },
      scales: {
        y: {
          beginAtZero: true,
          border: { display: false },
          grid: { color: theme.grid, drawTicks: false },
          title: {
            display: !!yAxisTitle,
            text: yAxisTitle || '',
            color: theme.tick,
            font: { size: 11, weight: '600' },
          },
          ticks: {
            color: theme.tick,
            precision: 2,
            maxTicksLimit: 6,
            font: { size: 10 },
            padding: 6,
          },
        },
        x: {
          border: { display: false },
          grid: { display: false },
          ticks: {
            color: theme.tick,
            maxRotation: 0,
            autoSkip: true,
            maxTicksLimit: 8,
            font: { size: 10 },
            padding: 4,
          },
        },
      },
    }
  }
  function createTrafficChart(canvasEl) {
    var primary = 'rgb(15, 118, 110)'
    var txCol = 'rgb(234, 88, 12)'
    var ctx2d = canvasEl.getContext('2d')
    function makeGradient(colorTop, colorBottom) {
      var h = Math.max(220, (canvasEl.parentElement && canvasEl.parentElement.clientHeight) || 320)
      var g = ctx2d.createLinearGradient(0, 0, 0, h)
      g.addColorStop(0, colorTop)
      g.addColorStop(1, colorBottom)
      return g
    }
    var chart = new Chart(ctx2d, {
      type: 'line',
      data: {
        labels: [],
        datasets: [
          {
            label: 'استقبال RX',
            data: [],
            borderColor: primary,
            backgroundColor: makeGradient('rgba(15, 118, 110, 0.32)', 'rgba(15, 118, 110, 0.02)'),
            tension: 0.28,
            fill: true,
            pointRadius: 0,
            pointHoverRadius: 4,
            borderWidth: 2.4,
            spanGaps: true,
          },
          {
            label: 'إرسال TX',
            data: [],
            borderColor: txCol,
            backgroundColor: makeGradient('rgba(234, 88, 12, 0.24)', 'rgba(234, 88, 12, 0.02)'),
            tension: 0.28,
            fill: true,
            pointRadius: 0,
            pointHoverRadius: 4,
            borderWidth: 2.4,
            spanGaps: true,
          },
        ],
      },
      options: baseChartOptions('ميغابت/ث'),
    })
    chart.$tmTooltipFormatter = function (v) { return (typeof v === 'number' ? v.toFixed(3) : '0.000') + ' Mbps' }
    return chart
  }
  function createSingleMetricChart(canvasEl, label, yAxisTitle, color, formatter) {
    return new Chart(canvasEl.getContext('2d'), {
      type: 'line',
      data: {
        labels: [],
        datasets: [
          {
            label: label,
            data: [],
            borderColor: color,
            backgroundColor: 'rgba(15, 118, 110, 0.1)',
            tension: 0.24,
            fill: true,
            pointRadius: 0,
            pointHoverRadius: 3,
            borderWidth: 2,
            spanGaps: true,
          },
        ],
      },
      options: baseChartOptions(yAxisTitle, formatter),
    })
  }
  function createDualMetricChart(canvasEl, leftLabel, rightLabel, yAxisTitle, leftColor, rightColor, formatter) {
    var chart = new Chart(canvasEl.getContext('2d'), {
      type: 'line',
      data: {
        labels: [],
        datasets: [
          {
            label: leftLabel,
            data: [],
            borderColor: leftColor,
            backgroundColor: 'rgba(15, 118, 110, 0.12)',
            tension: 0.24,
            fill: true,
            pointRadius: 0,
            pointHoverRadius: 3,
            borderWidth: 2,
            spanGaps: true,
          },
          {
            label: rightLabel,
            data: [],
            borderColor: rightColor,
            backgroundColor: 'rgba(234, 88, 12, 0.08)',
            tension: 0.24,
            fill: true,
            pointRadius: 0,
            pointHoverRadius: 3,
            borderWidth: 2,
            spanGaps: true,
          },
        ],
      },
      options: baseChartOptions(yAxisTitle, formatter),
    })
    return chart
  }
  function resetChartSeries(chart, history) {
    history.labels = []
    history.left = []
    history.right = []
    history.absLeft = []
    history.absRight = []
    if (!chart) return
    chart.data.labels = []
    chart.data.datasets[0].data = []
    if (chart.data.datasets.length > 1) {
      chart.data.datasets[1].data = []
    }
    chart.update('none')
  }
  function appendChartPoint(chart, history, utcIso, leftValue, rightValue) {
    var t = utcIso ? new Date(utcIso) : new Date()
    var label = damascusTimeLabel(t)
    history.labels.push(label)
    history.left.push(typeof leftValue === 'number' ? +leftValue.toFixed(4) : null)
    history.right.push(typeof rightValue === 'number' ? +rightValue.toFixed(4) : null)
    while (history.labels.length > MAX_CHART_POINTS) {
      history.labels.shift()
      history.left.shift()
      history.right.shift()
    }
    if (!chart) return
    chart.data.labels = history.labels.slice()
    chart.data.datasets[0].data = history.left.slice()
    if (chart.data.datasets.length > 1) {
      chart.data.datasets[1].data = history.right.slice()
    }
    chart.update('none')
  }
  function appendDeltaChartPoint(chart, history, utcIso, absLeft, absRight, toDisplay) {
    if (!history.absLeft) history.absLeft = []
    if (!history.absRight) history.absRight = []
    var left = typeof absLeft === 'number' && isFinite(absLeft) ? absLeft : 0
    var right = typeof absRight === 'number' && isFinite(absRight) ? absRight : 0
    if (history.absLeft.length) {
      var prevLeft = history.absLeft[history.absLeft.length - 1]
      var prevRight = history.absRight[history.absRight.length - 1]
      if (left + 1 < prevLeft) {
        var dropLeft = prevLeft - left
        for (var i = 0; i < history.absLeft.length; i++) history.absLeft[i] -= dropLeft
      }
      if (right + 1 < prevRight) {
        var dropRight = prevRight - right
        for (var j = 0; j < history.absRight.length; j++) history.absRight[j] -= dropRight
      }
    }
    var t = utcIso ? new Date(utcIso) : new Date()
    var label = damascusTimeLabel(t)
    history.labels.push(label)
    history.absLeft.push(left)
    history.absRight.push(right)
    while (history.labels.length > MAX_CHART_POINTS) {
      history.labels.shift()
      history.absLeft.shift()
      history.absRight.shift()
    }
    var baseLeft = history.absLeft.length ? history.absLeft[0] : 0
    var baseRight = history.absRight.length ? history.absRight[0] : 0
    var display = typeof toDisplay === 'function' ? toDisplay : function (v) { return v }
    history.left = history.absLeft.map(function (v) {
      return +display(Math.max(0, v - baseLeft)).toFixed(4)
    })
    history.right = history.absRight.map(function (v) {
      return +display(Math.max(0, v - baseRight)).toFixed(4)
    })
    if (!chart) return
    chart.data.labels = history.labels.slice()
    chart.data.datasets[0].data = history.left.slice()
    if (chart.data.datasets.length > 1) {
      chart.data.datasets[1].data = history.right.slice()
    }
    chart.update('none')
  }
  window.initMikroTikTrafficMvc = function (options) {
    var opt = options || {}
    var isClientPortal = opt.mode === 'clientPortal'
    var hideIfaceUi = opt.hideIfaceUi === true
    var autoMatchDone = false
    var selectEl = document.getElementById('mikrotik-traffic-server')
    var selectAllServersBtnEl = document.getElementById('traffic-select-all-servers')
    var clearAllServersBtnEl = document.getElementById('traffic-clear-all-servers')
    var ifaceAllEl = document.getElementById('traffic-chart-iface-all')
    var ifaceListEl = document.getElementById('traffic-chart-iface-list')
    var ifaceHintEl = document.getElementById('traffic-chart-iface-hint')
    var ifaceSearchEl = document.getElementById('traffic-chart-iface-search')
    var chartOverlayEl = document.getElementById('traffic-chart-overlay')
    var canvasEl = document.getElementById('traffic-chart')
    var byteCanvasEl = document.getElementById('traffic-byte-chart')
    var packetCanvasEl = document.getElementById('traffic-packet-chart')
    var rateChartWrapEl = document.getElementById('traffic-rate-chart-wrap')
    var byteChartWrapEl = document.getElementById('traffic-byte-chart-wrap')
    var packetChartWrapEl = document.getElementById('traffic-packet-chart-wrap')
    var graphTogglesHostEl = document.getElementById('traffic-graph-toggles')
    var alertEl = document.getElementById('mikrotik-traffic-alert')
    var updatedEl = document.getElementById('mikrotik-traffic-updated')
    var staleSnapshotSeconds = Math.max(3, Number(opt.staleSnapshotSeconds) || 8)
    var lastLiveUtcIso = null
    var staleTimer = null
    function refreshStaleBadge() {
      if (!updatedEl || !lastLiveUtcIso) return
      var ageSec = Math.max(0, Math.round((Date.now() - new Date(lastLiveUtcIso).getTime()) / 1000))
      var base = 'آخر تحديث: ' + damascusDateTimeLabel(lastLiveUtcIso)
      if (ageSec >= staleSnapshotSeconds) {
        updatedEl.textContent = base + ' · متوقف منذ ' + ageSec + 'ث (بيانات قديمة)'
        updatedEl.classList.add('is-stale')
      } else {
        updatedEl.textContent = base + (ageSec > 0 ? ' · قبل ' + ageSec + 'ث' : ' · الآن')
        updatedEl.classList.remove('is-stale')
      }
    }
    function startStaleWatcher() {
      if (staleTimer) return
      staleTimer = setInterval(refreshStaleBadge, 2000)
    }
    function stopStaleWatcher() {
      if (staleTimer) {
        clearInterval(staleTimer)
        staleTimer = null
      }
    }
    var liveRxEl = document.getElementById('traffic-live-rx')
    var liveTxEl = document.getElementById('traffic-live-tx')
    var liveRxBytesEl = document.getElementById('traffic-live-rx-bytes')
    var liveTxBytesEl = document.getElementById('traffic-live-tx-bytes')
    var chartHintEl = document.getElementById('traffic-chart-hint')
    var activeSourceNameEl = document.getElementById('traffic-active-source-name')
    var kpiTotalEl = document.getElementById('traffic-kpi-total')
    var kpiUpEl = document.getElementById('traffic-kpi-up')
    var kpiDownEl = document.getElementById('traffic-kpi-down')
    var kpiBridgeEl = document.getElementById('traffic-kpi-bridge')
    var insightsBoxEl = document.getElementById('traffic-traffic-insights')
    var insightsTextEl = document.getElementById('traffic-traffic-insights-text')
    var TRAFFIC_PREFS_KEY = 'radatik.mikrotikTrafficPrefs.v1'
    var serverChipsEl = document.getElementById('traffic-server-chips')
    var pppoeTopEl = document.getElementById('traffic-pppoe-top')
    var pppoeTopListEl = document.getElementById('traffic-pppoe-top-list')
    var histFromEl = document.getElementById('traffic-hist-from')
    var histToEl = document.getElementById('traffic-hist-to')
    var histCustomRangeEl = document.getElementById('traffic-hist-custom-range')
    var compareFromEl = document.getElementById('traffic-compare-from')
    var compareToEl = document.getElementById('traffic-compare-to')
    var compareCustomRangeEl = document.getElementById('traffic-compare-custom-range')
    function syncServerChipsFromSelect() {
      if (!serverChipsEl || !selectEl) return
      serverChipsEl.innerHTML = ''
      for (var i = 0; i < selectEl.options.length; i++) {
        var opt = selectEl.options[i]
        if (!opt) continue
        var btn = document.createElement('button')
        btn.type = 'button'
        btn.className = 'tm-chip' + (opt.selected ? ' is-active' : '')
        btn.setAttribute('data-server-id', opt.value)
        var name = String(opt.getAttribute('data-server-name') || opt.textContent || '').trim()
        var hostText = String(opt.textContent || '')
        var host = ''
        var sep = hostText.lastIndexOf('—')
        if (sep >= 0) host = hostText.slice(sep + 1).trim()
        btn.innerHTML =
          '<span>' + escapeHtml(name) + '</span>' +
          (host ? '<span class="tm-chip-host">' + escapeHtml(host) + '</span>' : '')
        serverChipsEl.appendChild(btn)
      }
    }
    function setServerSelectedById(serverId, selected) {
      if (!selectEl) return
      for (var i = 0; i < selectEl.options.length; i++) {
        if (String(selectEl.options[i].value) === String(serverId)) {
          selectEl.options[i].selected = !!selected
          break
        }
      }
    }
    function syncPeriodBar(barEl, selectPeriodEl, customEl) {
      if (!barEl || !selectPeriodEl) return
      var value = String(selectPeriodEl.value || 'month')
      var buttons = barEl.querySelectorAll('[data-period]')
      for (var i = 0; i < buttons.length; i++) {
        buttons[i].classList.toggle('is-active', buttons[i].getAttribute('data-period') === value)
      }
      if (customEl) customEl.classList.toggle('is-open', value === 'custom')
    }
    function wirePeriodBar(barEl, selectPeriodEl, customEl, onChange) {
      if (!barEl || !selectPeriodEl) return
      syncPeriodBar(barEl, selectPeriodEl, customEl)
      barEl.addEventListener('click', function (e) {
        var btn = e.target && e.target.closest ? e.target.closest('[data-period]') : null
        if (!btn) return
        selectPeriodEl.value = btn.getAttribute('data-period') || 'month'
        syncPeriodBar(barEl, selectPeriodEl, customEl)
        if (selectPeriodEl.value !== 'custom' && typeof onChange === 'function') onChange()
      })
    }
    function updatePppoeTopPanel(interfaces) {
      if (!pppoeTopEl || !pppoeTopListEl) return
      var includePppoeEl = document.getElementById('traffic-include-pppoe')
      var enabled = !!(includePppoeEl && includePppoeEl.checked)
      var rows = (interfaces || []).filter(isLikelyPppoeRow)
      if (!enabled || !rows.length) {
        pppoeTopEl.classList.add('is-hidden')
        pppoeTopListEl.innerHTML = ''
        return
      }
      rows.sort(function (a, b) {
        return ((b.rxBps || 0) + (b.txBps || 0)) - ((a.rxBps || 0) + (a.txBps || 0))
      })
      rows = rows.slice(0, 12)
      pppoeTopEl.classList.remove('is-hidden')
      pppoeTopListEl.innerHTML = rows.map(function (r) {
        var label = r.displayName || r.name || '—'
        return (
          '<div class="tm-pppoe-row">' +
          '<span>' + escapeHtml(label) + '</span>' +
          '<strong>↓ ' + escapeHtml(formatBps(r.rxBps)) +
          ' · ↑ ' + escapeHtml(formatBps(r.txBps)) + '</strong>' +
          '</div>'
        )
      }).join('')
    }
    function normalizeGraphVisibility(v) {
      var input = v && typeof v === 'object' ? v : {}
      return {
        rate: input.rate !== false,
        byte: input.byte !== false,
        packet: input.packet !== false,
      }
    }
    function normalizeSourceSpec(spec) {
      if (!spec || typeof spec !== 'object') return null
      if (spec.type === 'all') return { type: 'all' }
      if (spec.type === 'names' && Array.isArray(spec.names)) {
        var names = spec.names
          .map(function (x) { return String(x || '').trim() })
          .filter(Boolean)
        if (names.length) return { type: 'names', names: names }
      }
      return null
    }
    function loadTrafficPrefs() {
      try {
        var raw = window.localStorage.getItem(TRAFFIC_PREFS_KEY)
        if (!raw) return { lastServerId: null, sourceByServer: {}, graphVisibility: normalizeGraphVisibility(null) }
        var parsed = JSON.parse(raw)
        if (!parsed || typeof parsed !== 'object') return { lastServerId: null, sourceByServer: {}, graphVisibility: normalizeGraphVisibility(null) }
        var sourceByServer = {}
        if (parsed.sourceByServer && typeof parsed.sourceByServer === 'object') {
          var keys = Object.keys(parsed.sourceByServer)
          for (var i = 0; i < keys.length; i++) {
            var serverKey = String(keys[i])
            var spec = normalizeSourceSpec(parsed.sourceByServer[serverKey])
            if (spec) sourceByServer[serverKey] = spec
          }
        }
        return {
          lastServerId: Number.isFinite(parsed.lastServerId) ? parsed.lastServerId : null,
          sourceByServer: sourceByServer,
          graphVisibility: normalizeGraphVisibility(parsed.graphVisibility),
        }
      } catch (e) {
        return { lastServerId: null, sourceByServer: {}, graphVisibility: normalizeGraphVisibility(null) }
      }
    }
    function saveTrafficPrefs(prefs) {
      try {
        window.localStorage.setItem(TRAFFIC_PREFS_KEY, JSON.stringify(prefs))
      } catch (e) {}
    }
    var trafficPrefs = loadTrafficPrefs()
    if (chartHintEl) chartHintEl.textContent = 'الأزرق استقبال (ما يدخل) والبرتقالي إرسال (ما يخرج). المحور الأفقي وقت التحديث.'
    function setLiveValues(rateRxMbps, rateTxMbps, rxBytes, txBytes) {
      if (liveRxEl) liveRxEl.textContent = formatBps(rateRxMbps * 1e6)
      if (liveTxEl) liveTxEl.textContent = formatBps(rateTxMbps * 1e6)
      if (liveRxBytesEl) liveRxBytesEl.textContent = formatBytes(rxBytes)
      if (liveTxBytesEl) liveTxBytesEl.textContent = formatBytes(txBytes)
    }
    function clearLiveRates() {
      if (liveRxEl) liveRxEl.textContent = '—'
      if (liveTxEl) liveTxEl.textContent = '—'
      if (liveRxBytesEl) liveRxBytesEl.textContent = '—'
      if (liveTxBytesEl) liveTxBytesEl.textContent = '—'
    }
    function applyGraphVisibility() {
      if (!graphTogglesHostEl) return
      var buttonMap = {
        rate: graphTogglesHostEl.querySelector('[data-graph-toggle="rate"]'),
        byte: graphTogglesHostEl.querySelector('[data-graph-toggle="byte"]'),
        packet: graphTogglesHostEl.querySelector('[data-graph-toggle="packet"]'),
      }
      var prefsVisibility = normalizeGraphVisibility(trafficPrefs.graphVisibility)
      if (buttonMap.rate) buttonMap.rate.classList.toggle('is-active', prefsVisibility.rate)
      if (buttonMap.byte) buttonMap.byte.classList.toggle('is-active', prefsVisibility.byte)
      if (buttonMap.packet) buttonMap.packet.classList.toggle('is-active', prefsVisibility.packet)
      function isEnabled(key) {
        var btn = buttonMap[key]
        return !!(btn && btn.classList.contains('is-active'))
      }
      var showRate = isEnabled('rate')
      var showByte = isEnabled('byte')
      var showPacket = isEnabled('packet')
      if (rateChartWrapEl) rateChartWrapEl.classList.toggle('d-none', !showRate)
      if (byteChartWrapEl) byteChartWrapEl.classList.toggle('d-none', !showByte)
      if (packetChartWrapEl) packetChartWrapEl.classList.toggle('d-none', !showPacket)
      if (trafficChart && showRate) trafficChart.resize()
      if (byteChart && showByte) byteChart.resize()
      if (packetChart && showPacket) packetChart.resize()
    }
    function updateInterfaceKpis(interfaces) {
      var list = (interfaces || []).filter(function (row) { return !isLikelyPppoeRow(row) })
      var total = list.length
      var up = 0
      var bridge = 0
      for (var i = 0; i < list.length; i++) {
        if (list[i].running) up++
        if (list[i].isBridge || list[i].memberOfBridge) bridge++
      }
      var down = total - up
      if (kpiTotalEl) kpiTotalEl.textContent = String(total)
      if (kpiUpEl) kpiUpEl.textContent = String(up)
      if (kpiDownEl) kpiDownEl.textContent = String(down >= 0 ? down : 0)
      if (kpiBridgeEl) kpiBridgeEl.textContent = String(bridge)
      updatePppoeTopPanel(interfaces || [])
    }
    function resetInsightsNeutral() {
      if (!opt.showInsights || !insightsTextEl) return
      if (insightsBoxEl) {
        insightsBoxEl.classList.remove(
          'alert-success',
          'alert-warning',
          'alert-danger',
          'alert-info',
          'alert-secondary'
        )
        insightsBoxEl.classList.add('alert-light', 'border')
      }
      insightsTextEl.textContent = 'بانتظار بيانات الترافك لتحليل الحالة…'
    }
    function updateTrafficInsights(rxMbps, txMbps, chartActiveForInsight) {
      if (!opt.showInsights || !insightsTextEl) return
      if (!chartActiveForInsight) {
        insightsTextEl.textContent = hideIfaceUi
          ? 'بانتظار بيانات الترافك لعرض الملاحظات…'
          : 'حدّد مصدر المخطط (واجهة أو مجموع) لعرض ملاحظات تتعلق بحركة الترافك.'
        if (insightsBoxEl) {
          insightsBoxEl.classList.remove('alert-success', 'alert-warning', 'alert-danger', 'alert-info', 'alert-secondary')
          insightsBoxEl.classList.add('alert-light', 'border')
        }
        return
      }
      var rx = typeof rxMbps === 'number' && isFinite(rxMbps) ? rxMbps : 0
      var tx = typeof txMbps === 'number' && isFinite(txMbps) ? txMbps : 0
      var total = rx + tx
      if (insightsBoxEl) {
        insightsBoxEl.classList.remove(
          'alert-light',
          'alert-success',
          'alert-warning',
          'alert-danger',
          'alert-info',
          'alert-secondary'
        )
      }
      var msg = ''
      var alertCls = 'alert-info'
      var ratioNote = ''
      if (!isClientPortal && rx > 1 && tx > 0.2 && rx > tx * 6) {
        ratioNote = ' الاستقبال أكبر بكثير من الإرسال، وهذا معتاد حين يحمّل المشتركون أكثر مما يرفعون.'
      } else if (!isClientPortal && tx > 1 && rx > 0.2 && tx > rx * 3) {
        ratioNote = ' الإرسال أعلى من الاستقبال بشكل غير معتاد؛ راجع اتجاه المنفذ أو وجود رفع كثيف.'
      }
      if (isClientPortal) {
        if (total < 0.05) {
          msg =
            'تدفق ضئيل جداً أو لا يوجد نشاط ملحوظ وفق الواجهة المختارة — قد يعني عدم استخدام فعلي أو واجهة لا تحمل جلسة الاشتراك.'
          alertCls = 'alert-secondary'
        } else if (total < 2) {
          msg = 'استخدام خفيف: مناسب للتصفح والاستخدام اليومي العادي على الرابط.'
          alertCls = 'alert-success'
        } else if (total < 20) {
          msg =
            'استخدام متوسط إلى مرتفع نسبياً. إذا لاحظت بطئاً، راجع الأجهزة المتصلة أو التحميلات الكبيرة.'
          alertCls = 'alert-info'
        } else if (total < 80) {
          msg =
            'تحميل مرتفع على الرابط. قد يؤثر على السرعة إذا كان اشتراكك محدود السرعة أو الشبكة مشغولة.'
          alertCls = 'alert-warning'
        } else {
          msg =
            'تحميل مرتفع جداً — غالباً عدة أجهزة أو بث/تحميل ثقيل. راقب الاستخدام أو تواصل مع الدعم إذا كان الأداء غير مقبول.'
          alertCls = 'alert-danger'
        }
      } else if (total < 0.05) {
        msg = 'شبه لا حركة على المصدر المختار. إما المنفذ خامل، أو أن الاختيار لا يمر منه الترافك الفعلي.'
        alertCls = 'alert-secondary'
      } else if (total < 5) {
        msg = 'حركة خفيفة الآن. الخط منخفض، والقفزات الصغيرة تعني استخداماً متقطعاً.' + ratioNote
        alertCls = 'alert-success'
      } else if (total < 50) {
        msg = 'حركة متوسطة. راقب إن كان خط الاستقبال الأزرق يلازم سقفاً ثابتاً لفترة طويلة.' + ratioNote
        alertCls = 'alert-info'
      } else if (total < 200) {
        msg = 'حركة مرتفعة. إن بقي الخط قريباً من أعلاه فترات طويلة فالمنفذ أو الوصلة تقترب من الامتلاء.' + ratioNote
        alertCls = 'alert-warning'
      } else {
        msg = 'حركة عالية جداً على هذا المصدر. قارنها بسعة المنفذ؛ استمرارها يعني ازدحاماً أو حاجة لتوزيع الحمل.' + ratioNote
        alertCls = 'alert-danger'
      }
      insightsTextEl.textContent = msg
      if (insightsBoxEl) insightsBoxEl.classList.add(alertCls, 'border')
    }
    if (!selectEl || typeof Chart === 'undefined') {
      return
    }
    var chartHistory = { labels: [], left: [], right: [] }
    var byteChartHistory = { labels: [], left: [], right: [] }
    var packetChartHistory = { labels: [], left: [], right: [] }
    var trafficChart = canvasEl ? createTrafficChart(canvasEl) : null
    var byteChart = byteCanvasEl
      ? createDualMetricChart(byteCanvasEl, 'استقبال', 'إرسال', 'ميغابايت خلال النافذة', 'rgb(15, 118, 110)', 'rgb(234, 88, 12)', formatMbDelta)
      : null
    var packetChart = packetCanvasEl
      ? createDualMetricChart(packetCanvasEl, 'استقبال', 'إرسال', 'آلاف الحزم خلال النافذة', 'rgb(15, 118, 110)', 'rgb(234, 88, 12)', formatPacketDelta)
      : null
    var lastChartAppendAt = 0
    var pendingChartSample = null
    var chartSampleTimer = null
    function flushLiveChartSample() {
      chartSampleTimer = null
      var sample = pendingChartSample
      pendingChartSample = null
      if (!sample || !sample.agg) return
      lastChartAppendAt = Date.now()
      var agg = sample.agg
      var isoUtc = sample.isoUtc
      appendChartPoint(trafficChart, chartHistory, isoUtc, agg.rxBps / 1e6, agg.txBps / 1e6)
      appendDeltaChartPoint(
        byteChart,
        byteChartHistory,
        isoUtc,
        agg.rxBytes,
        agg.txBytes,
        function (bytes) { return bytes / (1024 * 1024) }
      )
      appendDeltaChartPoint(
        packetChart,
        packetChartHistory,
        isoUtc,
        agg.rxPackets,
        agg.txPackets,
        function (packets) { return packets / 1000 }
      )
    }
    function queueLiveChartSample(isoUtc, agg) {
      pendingChartSample = { isoUtc: isoUtc, agg: agg }
      var elapsed = Date.now() - lastChartAppendAt
      if (elapsed >= 700) {
        if (chartSampleTimer) {
          clearTimeout(chartSampleTimer)
          chartSampleTimer = null
        }
        flushLiveChartSample()
        return
      }
      if (chartSampleTimer) return
      chartSampleTimer = setTimeout(flushLiveChartSample, Math.max(50, 700 - elapsed))
    }
    function updateActiveSourceName(spec) {
      if (!activeSourceNameEl) return
      if (!spec) {
        activeSourceNameEl.textContent = ''
        return
      }
      if (spec.type === 'all') {
        activeSourceNameEl.textContent = 'المصدر النشط: مجموع المنافذ الثابتة (بدون جلسات PPPoE)'
        return
      }
      if (spec.type === 'names' && spec.names && spec.names.length === 1) {
        var selectedKey = spec.names[0]
        var selectedLabel = selectedKey
        if (ifaceListEl) {
          var boxes = ifaceListEl.querySelectorAll('input[type="checkbox"][data-iface]')
          for (var bi = 0; bi < boxes.length; bi++) {
            if (boxes[bi].getAttribute('data-iface') !== selectedKey) continue
            var lbl = boxes[bi].nextElementSibling
            selectedLabel = lbl ? String(lbl.textContent || '').trim() : selectedKey
            break
          }
        }
        activeSourceNameEl.textContent = 'الواجهة النشطة: ' + selectedLabel
        return
      }
      if (spec.type === 'names' && spec.names && spec.names.length > 1) {
        activeSourceNameEl.textContent = 'المصدر النشط: ' + spec.names.length + ' واجهات محددة'
        return
      }
      activeSourceNameEl.textContent = ''
    }
    var connection = null
    var currentTargets = []
    var latestSnapshots = {}
    var lastInterfaces = []
    var pickerByKey = {}
    function rememberPickerRows(rows, replaceListedServers) {
      var list = rows || []
      if (replaceListedServers) {
        var servers = {}
        for (var s = 0; s < list.length; s++) {
          if (list[s] && list[s].serverId) servers[String(list[s].serverId)] = true
        }
        var oldKeys = Object.keys(pickerByKey)
        for (var ok = 0; ok < oldKeys.length; ok++) {
          var oldRow = pickerByKey[oldKeys[ok]]
          if (oldRow && servers[String(oldRow.serverId)]) delete pickerByKey[oldKeys[ok]]
        }
      }
      for (var i = 0; i < list.length; i++) {
        var row = list[i]
        if (!row || !row.sourceKey) continue
        var prev = pickerByKey[row.sourceKey]
        if (prev && !replaceListedServers) {
          if ((row.rxBps || 0) > 0 || (row.txBps || 0) > 0 || (row.rxBytes || 0) > 0 || (row.txBytes || 0) > 0) {
            prev.rxBps = row.rxBps
            prev.txBps = row.txBps
            prev.rxBytes = row.rxBytes
            prev.txBytes = row.txBytes
            prev.rxPackets = row.rxPackets
            prev.txPackets = row.txPackets
            prev.running = row.running
          }
          continue
        }
        pickerByKey[row.sourceKey] = row
      }
    }
    function pickerRows() {
      var metas = getSelectedMetas(selectEl)
      var allow = {}
      for (var i = 0; i < metas.length; i++) allow[String(metas[i].id)] = true
      var out = []
      var keys = Object.keys(pickerByKey)
      for (var k = 0; k < keys.length; k++) {
        var row = pickerByKey[keys[k]]
        if (row && allow[String(row.serverId)]) out.push(row)
      }
      return out
    }
    function paintPicker(preserved) {
      if (!ifaceAllEl || !ifaceListEl || hideIfaceUi) return
      var display = pickerRows()
      refreshIfaceCheckboxes(ifaceAllEl, ifaceListEl, ifaceHintEl, display, preserved)
      setIfaceListEnabled(ifaceListEl, getSelectedMetas(selectEl).length > 0)
    }
    function saveCurrentServerPreference(meta) {
      trafficPrefs.lastServerId = meta && meta.id ? meta.id : null
      saveTrafficPrefs(trafficPrefs)
    }
    function getSavedSourceForServer(serverId) {
      if (!serverId) return null
      var key = String(serverId)
      return normalizeSourceSpec(trafficPrefs.sourceByServer[key]) || null
    }
    function saveCurrentSourcePreference() {
      if (hideIfaceUi) return
      var spec = getSourceSpecFromUI(ifaceAllEl, ifaceListEl)
      var metas = getSelectedMetas(selectEl)
      if (!metas.length) return
      for (var i = 0; i < metas.length; i++) {
        var key = String(metas[i].id)
        if (!spec) {
          delete trafficPrefs.sourceByServer[key]
        } else {
          trafficPrefs.sourceByServer[key] = normalizeSourceSpec(spec)
        }
      }
      saveTrafficPrefs(trafficPrefs)
    }
    function applySavedSourceToUi(savedSpec) {
      if (hideIfaceUi || !savedSpec || !ifaceAllEl || !ifaceListEl) return false
      var boxes = ifaceListEl.querySelectorAll('input[type="checkbox"][data-iface]')
      if (!boxes || !boxes.length) return false
      if (savedSpec.type === 'all') {
        ifaceAllEl.checked = true
        for (var i = 0; i < boxes.length; i++) boxes[i].checked = false
        return true
      }
      if (savedSpec.type === 'names' && savedSpec.names && savedSpec.names.length) {
        var wanted = {}
        for (var j = 0; j < savedSpec.names.length; j++) wanted[savedSpec.names[j]] = true
        var matched = 0
        for (var k = 0; k < boxes.length; k++) {
          var nm = boxes[k].getAttribute('data-iface')
          var isMatch = !!wanted[nm]
          boxes[k].checked = isMatch
          if (isMatch) matched++
        }
        ifaceAllEl.checked = false
        return matched > 0
      }
      return false
    }
    function buildAutoMatchSpec(interfaces, userName) {
      var raw = String(userName || '').trim()
      if (!raw) return { type: 'all' }
      var uname = raw.toLowerCase()
      var candidates = [
        '<pppoe-' + raw + '>',
        '<' + raw + '>',
        raw,
        'pppoe-' + raw,
        '<pppoe-' + uname + '>',
        '<' + uname + '>',
        uname,
        'pppoe-' + uname,
      ]
      function pickKey(row) {
        return String(row.sourceKey || row.name || '')
      }
      if (interfaces && interfaces.length) {
        for (var c = 0; c < candidates.length; c++) {
          var want = candidates[c].toLowerCase()
          for (var i = 0; i < interfaces.length; i++) {
            var n = interfaces[i].name
            if (!n) continue
            if (n.toLowerCase() === want) return { type: 'names', names: [pickKey(interfaces[i])] }
          }
        }
        for (var j = 0; j < interfaces.length; j++) {
          var n2 = interfaces[j].name
          if (!n2) continue
          var nm = n2.toLowerCase()
          if (nm.indexOf(uname) >= 0 || nm.indexOf('pppoe-' + uname) >= 0) {
            return { type: 'names', names: [pickKey(interfaces[j])] }
          }
        }
      }
      // حتى قبل ظهور الواجهة في اللقطة: اطلب التركيز بأسماء PPPoE المتوقعة.
      return { type: 'names', names: candidates }
    }
    function getEffectiveSourceSpec() {
      if (hideIfaceUi) return buildAutoMatchSpec(lastInterfaces, opt.autoMatchUserName)
      var ui = getSourceSpecFromUI(ifaceAllEl, ifaceListEl)
      if (ui) return ui
      // Username deep-link: keep SignalR focused on expected PPPoE names until UI match lands.
      if (opt.autoMatchUserName && !autoMatchDone) {
        return buildAutoMatchSpec(lastInterfaces.length ? lastInterfaces : null, opt.autoMatchUserName)
      }
      return null
    }
    function ifaceMatchesUserName(dataIface, labelText, userName) {
      var raw = String(userName || '').trim()
      if (!raw) return false
      var uname = raw.toLowerCase()
      var nm = String(dataIface || '').toLowerCase()
      var bare = nm
      var sep = bare.indexOf('::')
      if (sep >= 0) bare = bare.slice(sep + 2)
      var label = String(labelText || '').toLowerCase()
      if (
        bare === uname ||
        bare === '<' + uname + '>' ||
        bare === '<pppoe-' + uname + '>' ||
        bare === 'pppoe-' + uname ||
        bare.indexOf('pppoe-' + uname) >= 0 ||
        nm.indexOf('pppoe-' + uname) >= 0
      ) {
        return true
      }
      return label.indexOf(uname) >= 0
    }
    function tryAutoMatchUserIface() {
      if (hideIfaceUi || !opt.autoMatchUserName || autoMatchDone || !ifaceAllEl || !ifaceListEl) return false
      var raw = String(opt.autoMatchUserName || '').trim()
      if (!raw) {
        autoMatchDone = true
        return false
      }
      var boxes = ifaceListEl.querySelectorAll('input[type="checkbox"][data-iface]')
      if (!boxes || !boxes.length) return false
      var matchedEl = null
      for (var ai = 0; ai < boxes.length; ai++) {
        var itemEl = boxes[ai].closest ? boxes[ai].closest('.tm-iface-item') : null
        var label = String((itemEl && itemEl.textContent) || '')
        if (ifaceMatchesUserName(boxes[ai].getAttribute('data-iface'), label, raw)) {
          matchedEl = boxes[ai]
          break
        }
      }
      if (!matchedEl) return false
      ifaceAllEl.checked = false
      for (var ak = 0; ak < boxes.length; ak++) {
        boxes[ak].checked = boxes[ak] === matchedEl
      }
      autoMatchDone = true
      saveCurrentSourcePreference()
      updateChartOverlay()
      updateActiveSourceName(getEffectiveSourceSpec())
      pushTrafficFocus()
      return true
    }
    function preserveIfaceSelection() {
      if (hideIfaceUi) return { all: false, names: [] }
      var spec = getSourceSpecFromUI(ifaceAllEl, ifaceListEl)
      if (!spec) return { all: false, names: [] }
      if (spec.type === 'all') return { all: true, names: [] }
      return { all: false, names: spec.names.slice() }
    }
    function updateChartOverlay() {
      if (!chartOverlayEl) return
      var hasServer = getSelectedMetas(selectEl).length > 0
      var spec = getEffectiveSourceSpec()
      var ready = hasServer && isChartSourceReady(spec)
      chartOverlayEl.classList.toggle('d-none', ready)
      var span = chartOverlayEl.querySelector('span')
      if (span && !ready) {
        if (hideIfaceUi) {
          span.textContent = hasServer
            ? 'جاري استقبال بيانات الترافك من الخادم…'
            : 'اختر الخادم ثم انتظر التحديث.'
        } else {
          span.textContent = hasServer
            ? 'حدّد مصدر المخطط: واجهة أو أكثر، أو «مجموع كل الواجهات».'
            : 'اختر الخادم ثم حدّد مصدر المخطط (واجهة أو أكثر، أو مجموع كل الواجهات).'
        }
      }
    }
    function clearTrafficUi() {
      resetChartSeries(trafficChart, chartHistory)
      resetChartSeries(byteChart, byteChartHistory)
      resetChartSeries(packetChart, packetChartHistory)
      clearLiveRates()
      if (activeSourceNameEl) activeSourceNameEl.textContent = ''
      lastInterfaces = []
      if (ifaceAllEl) {
        ifaceAllEl.checked = false
        ifaceAllEl.disabled = true
      }
      if (ifaceListEl) {
        ifaceListEl.innerHTML = ''
        if (ifaceHintEl) {
          ifaceHintEl.textContent = 'اختر خادماً أولاً ثم حدّد واجهة أو أكثر، أو «مجموع كل الواجهات».'
          ifaceHintEl.classList.remove('d-none')
        }
        setIfaceListEnabled(ifaceListEl, false)
      }
      updateInterfaceKpis([])
      updateChartOverlay()
      resetInsightsNeutral()
    }
    function showError(msg) {
      if (!alertEl) return
      alertEl.textContent = msg
      alertEl.classList.remove('d-none')
    }
    function clearError() {
      if (!alertEl) return
      alertEl.classList.add('d-none')
      alertEl.textContent = ''
    }
    function mergeInterfacesFromSnapshots() {
      var metas = getSelectedMetas(selectEl)
      if (!metas.length) return { utcIso: null, interfaces: [] }
      var selectedById = {}
      for (var i = 0; i < metas.length; i++) selectedById[String(metas[i].id)] = metas[i]
      var merged = []
      var latestIso = null
      var snapshotKeys = Object.keys(latestSnapshots)
      var hasMultiServer = metas.length > 1
      for (var s = 0; s < snapshotKeys.length; s++) {
        var key = snapshotKeys[s]
        var snap = latestSnapshots[key]
        if (!snap || !selectedById[String(snap.serverId)]) continue
        if (snap.utcIso && (!latestIso || new Date(snap.utcIso) > new Date(latestIso))) {
          latestIso = snap.utcIso
        }
        var serverTitle = String(snap.serverName || selectedById[String(snap.serverId)].serverName || ('Server ' + snap.serverId))
        var list = Array.isArray(snap.interfaces) ? snap.interfaces : []
        for (var j = 0; j < list.length; j++) {
          var row = list[j] || {}
          var ifaceName = String(row.name || '')
          if (!ifaceName) continue
          merged.push(Object.assign({}, row, {
            sourceKey: String(snap.serverId) + '::' + ifaceName,
            displayName: hasMultiServer ? (serverTitle + ' — ' + ifaceName) : ifaceName,
            serverId: snap.serverId,
            serverName: serverTitle,
          }))
        }
      }
      return { utcIso: latestIso, interfaces: merged }
    }
    function applyTraffic(isoUtc, interfaces) {
      var list = interfaces || []
      rememberPickerRows(list, false)
      var display = pickerRows()
      if (!display.length) display = list
      lastInterfaces = list
      updateInterfaceKpis(display)
      var preserved = preserveIfaceSelection()
      if (ifaceAllEl && ifaceListEl && !hideIfaceUi) {
        refreshIfaceCheckboxes(ifaceAllEl, ifaceListEl, ifaceHintEl, display, preserved)
        if (!preserved.all && !preserved.names.length) {
          var selectedMetas = getSelectedMetas(selectEl)
          var savedSpec = selectedMetas.length ? getSavedSourceForServer(selectedMetas[0].id) : null
          if (savedSpec) {
            applySavedSourceToUi(savedSpec)
          }
        }
        setIfaceListEnabled(ifaceListEl, getSelectedMetas(selectEl).length > 0)
      }
      if (!hideIfaceUi && opt.autoMatchUserName && !autoMatchDone && list.length) {
        tryAutoMatchUserIface()
      }
      updateChartOverlay()
      var spec = getEffectiveSourceSpec()
      updateActiveSourceName(spec)
      var chartActive = getSelectedMetas(selectEl).length > 0 && isChartSourceReady(spec)
      if (chartActive && list.length) {
        var agg = aggregateSelectedInterfaces(list, spec)
        var rxMbps = agg.rxBps / 1e6
        var txMbps = agg.txBps / 1e6
        setLiveValues(rxMbps, txMbps, agg.rxBytes, agg.txBytes)
        if (isoUtc) {
          queueLiveChartSample(isoUtc, agg)
        }
        updateTrafficInsights(rxMbps, txMbps, true)
      } else {
        clearLiveRates()
        updateTrafficInsights(0, 0, false)
      }
    }
    function stopCurrent() {
      return Promise.resolve()
        .then(function () {
          if (connection && currentTargets.length) {
            var leaves = []
            for (var i = 0; i < currentTargets.length; i++) {
              (function (t) {
                leaves.push(connection.invoke('LeaveTraffic', t.networkId, t.id).catch(function () {}))
              })(currentTargets[i])
            }
            return Promise.all(leaves)
          }
        })
        .then(function () {
          if (connection) {
            return connection.stop().catch(function () {})
          }
        })
        .then(function () {
          connection = null
          currentTargets = []
          latestSnapshots = {}
        })
    }
    function catalogsToMergedInterfaces(catalogs, metas) {
      var selectedById = {}
      for (var i = 0; i < metas.length; i++) selectedById[String(metas[i].id)] = metas[i]
      var hasMultiServer = metas.length > 1
      var merged = []
      var list = catalogs || []
      for (var c = 0; c < list.length; c++) {
        var cat = list[c]
        if (!cat || !selectedById[String(cat.serverId)]) continue
        var serverTitle = String(cat.serverName || selectedById[String(cat.serverId)].serverName || ('Server ' + cat.serverId))
        var ifaces = Array.isArray(cat.interfaces) ? cat.interfaces : []
        for (var j = 0; j < ifaces.length; j++) {
          var row = ifaces[j] || {}
          var ifaceName = String(row.name || '')
          if (!ifaceName) continue
          merged.push({
            name: ifaceName,
            type: row.type || '',
            running: !!row.running,
            isBridge: !!row.isBridge,
            memberOfBridge: row.memberOfBridge || null,
            rxBytes: 0,
            txBytes: 0,
            rxPackets: 0,
            txPackets: 0,
            rxBps: 0,
            txBps: 0,
            sourceKey: String(cat.serverId) + '::' + ifaceName,
            displayName: hasMultiServer ? (serverTitle + ' — ' + ifaceName) : ifaceName,
            serverId: cat.serverId,
            serverName: serverTitle,
          })
        }
      }
      return merged
    }
    function prefetchInterfaceCatalog(metas) {
      if (!metas || !metas.length || hideIfaceUi) return Promise.resolve()
      var ids = metas.map(function (m) { return m.id }).join(',')
      if (!ids) return Promise.resolve()
      if (ifaceHintEl) {
        ifaceHintEl.textContent = 'جاري تحميل قائمة الواجهات…'
        ifaceHintEl.classList.remove('d-none')
      }
      if (ifaceListEl && !pickerRows().length) {
        ifaceListEl.innerHTML =
          '<div class="text-muted py-1 d-flex align-items-center gap-2">' +
          '<span class="spinner-border spinner-border-sm" role="status" aria-hidden="true"></span>' +
          '<span>تحميل الواجهات…</span></div>'
        setIfaceListEnabled(ifaceListEl, true)
      }
      var includePppoeEl = document.getElementById('traffic-include-pppoe')
      var includeDynamic = !!(includePppoeEl && includePppoeEl.checked)
      var url =
        '/api/manager/traffic/interfaces?serverIds=' +
        encodeURIComponent(ids) +
        (includeDynamic ? '&includeDynamic=true' : '')
      return fetch(url, {
        credentials: 'same-origin',
        headers: { Accept: 'application/json' },
      })
        .then(function (r) {
          if (!r.ok) throw new Error('interfaces fetch failed')
          return r.json()
        })
        .then(function (catalogs) {
          var still = getSelectedMetas(selectEl)
          var stillIds = {}
          for (var i = 0; i < still.length; i++) stillIds[String(still[i].id)] = true
          var requestedOk = metas.every(function (m) { return stillIds[String(m.id)] })
          if (!requestedOk) return
          var merged = catalogsToMergedInterfaces(catalogs, still)
          if (!merged.length) {
            if (ifaceHintEl) {
              ifaceHintEl.textContent = 'بانتظار أول لقطة حية من السيرفر…'
              ifaceHintEl.classList.remove('d-none')
            }
            return
          }
          rememberPickerRows(merged, true)
          var preserved = preserveIfaceSelection()
          if (ifaceAllEl && ifaceListEl) {
            paintPicker(preserved)
            if (!preserved.all && !preserved.names.length) {
              if (opt.autoMatchUserName && tryAutoMatchUserIface()) {
                /* username deep-link selected the PPPoE session */
              } else {
                var savedSpec = still.length ? getSavedSourceForServer(still[0].id) : null
                if (savedSpec && !opt.autoMatchUserName) {
                  applySavedSourceToUi(savedSpec)
                } else if (!opt.autoMatchUserName) {
                  // Prefer suggested uplink (monitor-traffic); only fall back to «all» if none found.
                  ifaceAllEl.checked = false
                  ifaceAllEl.disabled = false
                  var boxes = ifaceListEl.querySelectorAll('input[type="checkbox"][data-iface]')
                  for (var bi = 0; bi < boxes.length; bi++) boxes[bi].checked = false
                  void tryApplySuggestedUplink(still).then(function () {
                    var anyChecked = false
                    var boxes2 = ifaceListEl.querySelectorAll('input[type="checkbox"][data-iface]')
                    for (var bj = 0; bj < boxes2.length; bj++) {
                      if (boxes2[bj].checked) { anyChecked = true; break }
                    }
                    if (!anyChecked) {
                      ifaceAllEl.checked = true
                      saveCurrentSourcePreference()
                      pushTrafficFocus()
                    }
                  })
                }
              }
            }
            setIfaceListEnabled(ifaceListEl, true)
          }
          lastInterfaces = merged
          updateInterfaceKpis(merged)
          updateChartOverlay()
          updateActiveSourceName(getEffectiveSourceSpec())
          pushTrafficFocus()
          scheduleHistoricalStats()
        })
        .catch(function () {
          if (ifaceHintEl) {
            ifaceHintEl.textContent = 'بانتظار الاتصال اللحظي لتحميل الواجهات…'
            ifaceHintEl.classList.remove('d-none')
          }
        })
    }
    function startFor(metas) {
      return stopCurrent().then(function () {
        if (!metas || !metas.length) {
          clearTrafficUi()
          return
        }
        clearError()
        resetChartSeries(trafficChart, chartHistory)
        resetChartSeries(byteChart, byteChartHistory)
        resetChartSeries(packetChart, packetChartHistory)
        clearLiveRates()
        lastInterfaces = []
        pickerByKey = {}
        if (ifaceAllEl) {
          ifaceAllEl.checked = false
          ifaceAllEl.disabled = true
        }
        if (ifaceListEl) {
          ifaceListEl.innerHTML = ''
          if (ifaceHintEl) {
            ifaceHintEl.textContent = 'جاري تحميل قائمة الواجهات…'
            ifaceHintEl.classList.remove('d-none')
          }
          setIfaceListEnabled(ifaceListEl, true)
        }
        updateChartOverlay()
        updateActiveSourceName(null)
        // Warm interface checkboxes from cache/API in parallel with SignalR connect.
        void prefetchInterfaceCatalog(metas)
        connection = new signalR.HubConnectionBuilder()
          .withUrl(hubUrl(), {
            withCredentials: true,
            transport: signalR.HttpTransportType.WebSockets | signalR.HttpTransportType.LongPolling,
          })
          .withAutomaticReconnect([0, 2000, 5000, 10000, 20000, 30000])
          .configureLogging(signalR.LogLevel.Warning)
          .build()
        try {
          connection.serverTimeoutInMilliseconds = 120000
          connection.keepAliveIntervalInMilliseconds = 15000
        } catch (e) {}
        connection.onreconnected(function () {
          var metas = currentTargets.slice()
          if (!metas.length) return
          var joins = []
          for (var ri = 0; ri < metas.length; ri++) {
            ;(function (t) {
              joins.push(connection.invoke('JoinTraffic', t.networkId, t.id))
            })(metas[ri])
          }
          Promise.all(joins)
            .then(function () { pushTrafficFocus() })
            .catch(function () {
              showError('انقطع الاتصال اللحظي ثم تعذّرت إعادة الاشتراك. حدّث الصفحة.')
            })
        })
        connection.on('trafficUpdate', function (payload) {
          clearError()
          if (payload && payload.serverId) {
            var incoming = payload.interfaces || []
            var hasCounters = false
            for (var ci = 0; ci < incoming.length; ci++) {
              var ir = incoming[ci] || {}
              if ((ir.rxBytes || 0) > 0 || (ir.txBytes || 0) > 0 || (ir.rxBps || 0) > 0 || (ir.txBps || 0) > 0) {
                hasCounters = true
                break
              }
            }
            // Catalog-only push (cached names, zero counters): refresh pickers, skip chart points.
            if (!hasCounters && !latestSnapshots[String(payload.serverId)]) {
              var metasNow = getSelectedMetas(selectEl)
              var catalogMerged = catalogsToMergedInterfaces(
                [{
                  serverId: payload.serverId,
                  serverName: payload.serverName || '',
                  interfaces: incoming,
                }],
                metasNow
              )
              if (catalogMerged.length && ifaceAllEl && ifaceListEl && !hideIfaceUi) {
                rememberPickerRows(catalogMerged, false)
                var preservedCat = preserveIfaceSelection()
                paintPicker(preservedCat)
                if (!preservedCat.all && !preservedCat.names.length) {
                  var savedCat = metasNow.length ? getSavedSourceForServer(metasNow[0].id) : null
                  if (savedCat) applySavedSourceToUi(savedCat)
                }
                setIfaceListEnabled(ifaceListEl, metasNow.length > 0)
                updateInterfaceKpis(pickerRows())
                updateChartOverlay()
              }
              return
            }
            latestSnapshots[String(payload.serverId)] = {
              serverId: payload.serverId,
              serverName: payload.serverName || '',
              utcIso: payload.utcIso || '',
              interfaces: incoming,
            }
          }
          var merged = mergeInterfacesFromSnapshots()
          if (merged.utcIso) {
            lastLiveUtcIso = merged.utcIso
            refreshStaleBadge()
            startStaleWatcher()
          }
          applyTraffic(merged.utcIso, merged.interfaces)
        })
        connection.on('trafficError', function (err) {
          showError((err && err.message) || 'حدث خطأ أثناء جلب الترافك من MikroTik.')
          refreshStaleBadge()
        })
        return connection
          .start()
          .then(function () {
            var joins = []
            for (var i = 0; i < metas.length; i++) {
              (function (t) {
                joins.push(connection.invoke('JoinTraffic', t.networkId, t.id))
              })(metas[i])
            }
            return Promise.all(joins)
          })
          .then(function () {
            currentTargets = metas.slice()
            pushTrafficFocus()
            startStaleWatcher()
          })
          .catch(function (err) {
            var raw = err && err.message ? String(err.message) : ''
            // SignalR often prefixes HubException text; keep the Arabic/server message when useful.
            var hubMsg = raw
              .replace(/^.*HubException[:\s]*/i, '')
              .replace(/^Error:\s*/i, '')
              .trim()
            var generic = isClientPortal
              ? 'تعذر فتح الاتصال اللحظي. تأكد من تسجيل الدخول، وأن خادم MikroTik مفعّل لحسابك، وأن الراوتر يقبل الاتصال من خادمنا.'
              : 'تعذر فتح الاتصال اللحظي. تأكد من تسجيل الدخول كمدير شركة وأن الراوتر يقبل الاتصال من الخادم.'
            var looksTechnical =
              !hubMsg ||
              hubMsg.length > 220 ||
              /failed to (complete|start|negotiate)|websocket|invocation|abort/i.test(hubMsg)
            showError(looksTechnical ? generic : hubMsg)
            stopStaleWatcher()
            return stopCurrent()
          })
      })
    }
    var histStatusEl = document.getElementById('traffic-hist-status')
    var histServerCardsEl = document.getElementById('traffic-hist-server-cards')
    var histAggregateEl = document.getElementById('traffic-hist-aggregate')
    var histIfaceWrapEl = document.getElementById('traffic-hist-iface-wrap')
    var histPeriodEl = document.getElementById('traffic-hist-period')
    var histRefreshEl = document.getElementById('traffic-hist-refresh')
    var histServerChartCanvas = document.getElementById('traffic-hist-server-chart')
    var histIfaceChartCanvas = document.getElementById('traffic-hist-iface-chart')
    var histIfaceChartWrap = document.getElementById('traffic-hist-iface-chart-wrap')
    var histTrendChartCanvas = document.getElementById('traffic-hist-trend-chart')
    var histTrendNoteEl = document.getElementById('traffic-hist-trend-note')
    var histIfaceNoteEl = document.getElementById('traffic-hist-iface-note')
    var histExportEl = document.getElementById('traffic-hist-export')
    var histLoadToken = 0
    var histDebounceTimer = null
    var histServerChart = null
    var histIfaceChart = null
    var histTrendChart = null
    var compareChart = null
    function pushTrafficFocus() {
      if (!connection || connection.state !== signalR.HubConnectionState.Connected) return
      var metas = getSelectedMetas(selectEl)
      var spec = getEffectiveSourceSpec()
      var includePppoeEl = document.getElementById('traffic-include-pppoe')
      var wantsUserFocus = !!(opt.autoMatchUserName && String(opt.autoMatchUserName).trim())
      for (var i = 0; i < metas.length; i++) {
        var t = metas[i]
        var all = !spec || spec.type === 'all'
        var names = []
        if (spec && spec.type === 'names' && spec.names) {
          // sourceKey is serverId::iface — strip for this server
          for (var n = 0; n < spec.names.length; n++) {
            var key = String(spec.names[n] || '')
            var sep = key.indexOf('::')
            if (sep > 0) {
              var sid = parseInt(key.slice(0, sep), 10)
              if (sid === t.id) names.push(key.slice(sep + 2))
            } else if (metas.length === 1) {
              names.push(key)
            }
          }
          all = names.length === 0
        }
        var includeDynamic =
          hideIfaceUi ||
          wantsUserFocus ||
          (!!(includePppoeEl && includePppoeEl.checked) && !all)
        if ((hideIfaceUi || wantsUserFocus) && !all && !names.length && wantsUserFocus) {
          var u = String(opt.autoMatchUserName || '').trim()
          if (u) {
            names = ['<pppoe-' + u + '>', '<' + u + '>', u, 'pppoe-' + u]
          }
        }
        connection
          .invoke('SetTrafficFocus', t.networkId, t.id, all, all ? null : names, includeDynamic)
          .catch(function () {})
      }
    }
    function tryApplySuggestedUplink(metas) {
      if (!metas || metas.length !== 1 || !ifaceListEl || !ifaceAllEl) return Promise.resolve()
      return fetch('/api/manager/traffic/suggest-uplink?serverId=' + encodeURIComponent(metas[0].id), {
        credentials: 'same-origin',
        headers: { Accept: 'application/json' },
      })
        .then(function (r) { return r.ok ? r.json() : null })
        .then(function (payload) {
          var name = payload && payload.interfaceName ? String(payload.interfaceName) : ''
          if (!name) return
          var wantKey = String(metas[0].id) + '::' + name
          var boxes = ifaceListEl.querySelectorAll('input[type="checkbox"][data-iface]')
          var found = null
          for (var i = 0; i < boxes.length; i++) {
            if (boxes[i].getAttribute('data-iface') === wantKey || boxes[i].getAttribute('data-iface') === name) {
              found = boxes[i]
              break
            }
          }
          if (!found) return
          ifaceAllEl.checked = false
          for (var j = 0; j < boxes.length; j++) boxes[j].checked = boxes[j] === found
          saveCurrentSourcePreference()
          updateChartOverlay()
          updateActiveSourceName(getEffectiveSourceSpec())
          pushTrafficFocus()
        })
        .catch(function () {})
    }
    function switchTrafficTab(tab) {
      var live = document.getElementById('traffic-panel-live')
      var reports = document.getElementById('traffic-panel-reports')
      var compare = document.getElementById('traffic-panel-compare')
      var buttons = document.querySelectorAll('#traffic-main-tabs [data-traffic-tab]')
      for (var i = 0; i < buttons.length; i++) {
        var active = buttons[i].getAttribute('data-traffic-tab') === tab
        buttons[i].classList.toggle('is-active', active)
        buttons[i].classList.toggle('active', active)
        buttons[i].setAttribute('aria-selected', active ? 'true' : 'false')
      }
      if (live) live.classList.toggle('d-none', tab !== 'live')
      if (reports) reports.classList.toggle('d-none', tab !== 'reports')
      if (compare) compare.classList.toggle('d-none', tab !== 'compare')
      if (tab === 'reports') scheduleHistoricalStats()
      if (tab === 'compare') loadCompareStats()
    }
    function pickPeriodMatch(periods, period) {
      if (!periods || !periods.length) return null
      var key = String(period || '').toLowerCase()
      for (var p = 0; p < periods.length; p++) {
        if (String(periods[p].periodKey).toLowerCase() === key) return periods[p]
      }
      return periods[0]
    }
    function toMbps(bps) {
      if (typeof bps !== 'number' || !isFinite(bps) || bps < 0) return 0
      return +(bps / 1e6).toFixed(3)
    }
    function destroyHistChart(chart) {
      if (chart && typeof chart.destroy === 'function') {
        try { chart.destroy() } catch (e) {}
      }
      return null
    }
    function renderPeriodCard(title, period, extraClass) {
      var samples = period && typeof period.samples === 'number' ? period.samples : 0
      var fromIso = period && period.fromUtcIso ? period.fromUtcIso : ''
      var toIso = period && period.toUtcIso ? period.toUtcIso : ''
      var rangeHint = ''
      if (fromIso && toIso) {
        try {
          rangeHint = damascusDateTimeLabel(fromIso) + ' → ' + damascusDateTimeLabel(toIso)
        } catch (e) {}
      }
      return (
        '<div class="tm-hist-card' + (extraClass ? ' ' + extraClass : '') + '">' +
        '<h3>' + escapeHtml(title) + '</h3>' +
        '<div class="tm-hist-meta">عينات: ' + samples +
        (rangeHint ? ' · ' + escapeHtml(rangeHint) : '') +
        '</div>' +
        '<div class="tm-metric-grid">' +
        '<div class="tm-metric-box is-rx">' +
        '<div class="tm-metric-k">استقبال — المتوسط</div>' +
        '<div class="tm-metric-v">' + escapeHtml(formatBps(period && period.rxAvgBps)) + '</div>' +
        '<div class="tm-metric-s">أدنى لحظة ' + escapeHtml(formatBps(period && period.rxMinBps)) +
        ' · الذروة ' + escapeHtml(formatBps(period && period.rxMaxBps)) + '</div>' +
        '</div>' +
        '<div class="tm-metric-box is-tx">' +
        '<div class="tm-metric-k">إرسال — المتوسط</div>' +
        '<div class="tm-metric-v">' + escapeHtml(formatBps(period && period.txAvgBps)) + '</div>' +
        '<div class="tm-metric-s">أدنى لحظة ' + escapeHtml(formatBps(period && period.txMinBps)) +
        ' · الذروة ' + escapeHtml(formatBps(period && period.txMaxBps)) + '</div>' +
        '</div></div></div>'
      )
    }
    function clearHistoricalStats(message) {
      if (histStatusEl) histStatusEl.textContent = message || 'اختر سيرفراً واحداً أو أكثر لعرض الإحصائيات.'
      if (histServerCardsEl) histServerCardsEl.innerHTML = ''
      if (histAggregateEl) histAggregateEl.innerHTML = ''
      if (histIfaceWrapEl) {
        histIfaceWrapEl.innerHTML = '<div class="text-muted small">' + escapeHtml(message || 'بانتظار اختيار السيرفر…') + '</div>'
      }
      histServerChart = destroyHistChart(histServerChart)
      histIfaceChart = destroyHistChart(histIfaceChart)
      histTrendChart = destroyHistChart(histTrendChart)
    }
    function renderTrendChart(serverStatsList, period) {
      histTrendChart = destroyHistChart(histTrendChart)
      if (!histTrendChartCanvas || typeof Chart === 'undefined' || !serverStatsList.length) return
      var first = serverStatsList[0]
      if (!first || !first.serverId) return
      var qs = buildPeriodQuery(period, histFromEl, histToEl)
      fetch(
        '/api/manager/traffic/server-trend?serverId=' +
          encodeURIComponent(first.serverId) +
          '&' +
          qs,
        { credentials: 'same-origin', headers: { Accept: 'application/json' } }
      )
        .then(function (r) { return r.ok ? r.json() : null })
        .then(function (payload) {
          var points = payload && payload.points ? payload.points : []
          var trendName = first.serverName || ''
          if (histTrendNoteEl) {
            histTrendNoteEl.textContent = !points.length
              ? 'لا توجد عينات اتجاه لهذه الفترة بعد. انتظر دورة الجمع ثم حدّث.'
              : (serverStatsList.length > 1 && trendName
                ? 'المنحنى لأول سيرفر محدد فقط: ' + trendName + '. كل نقطة متوسط تلك الفترة، والبطاقات أعلاه تشمل كل السيرفرات.'
                : 'كل نقطة متوسط الاستقبال والإرسال في تلك الساعة أو ذلك اليوم، وليست لقطة لحظية. صعود المنحنى يعني فترة أنشط.')
          }
          if (!points.length) return
          var shortWindow = ['1m', '15m', '30m', '1h', '12h', 'day', 'custom'].indexOf(period) >= 0
          histTrendChart = new Chart(histTrendChartCanvas.getContext('2d'), {
            type: 'line',
            data: {
              labels: points.map(function (p) {
                var d = new Date(p.bucketUtcIso)
                return shortWindow
                  ? damascusShortLabel(d)
                  : damascusFormat(d, { year: 'numeric', month: '2-digit', day: '2-digit' })
              }),
              datasets: [
                {
                  label: 'متوسط الاستقبال',
                  data: points.map(function (p) { return toMbps(p.rxAvgBps) }),
                  borderColor: 'rgb(15,118,110)',
                  backgroundColor: 'rgba(15,118,110,0.12)',
                  tension: 0.32,
                  fill: true,
                  pointRadius: 0,
                  borderWidth: 2,
                },
                {
                  label: 'متوسط الإرسال',
                  data: points.map(function (p) { return toMbps(p.txAvgBps) }),
                  borderColor: 'rgb(234,88,12)',
                  backgroundColor: 'rgba(234,88,12,0.1)',
                  tension: 0.32,
                  fill: true,
                  pointRadius: 0,
                  borderWidth: 2,
                },
              ],
            },
            options: {
              responsive: true,
              maintainAspectRatio: false,
              interaction: { mode: 'index', intersect: false },
              plugins: {
                legend: { position: 'bottom' },
                tooltip: {
                  callbacks: {
                    label: function (ctx) {
                      return ctx.dataset.label + ': ' + ctx.parsed.y + ' ميغابت/ث'
                    },
                  },
                },
              },
              scales: { y: { beginAtZero: true, title: { display: true, text: 'ميغابت/ث' } } },
            },
          })
        })
        .catch(function () {
          if (histTrendNoteEl) histTrendNoteEl.textContent = 'تعذر تحميل منحنى الاتجاه.'
        })
    }
    function updateExportLink(serverIds, period) {
      if (!histExportEl) return
      if (!serverIds) {
        histExportEl.removeAttribute('href')
        return
      }
      histExportEl.href =
        '/api/manager/traffic/export-report.csv?serverIds=' +
        encodeURIComponent(serverIds) +
        '&' +
        buildPeriodQuery(period, histFromEl, histToEl)
    }
    function loadCompareStats() {
      var statusEl = document.getElementById('traffic-compare-status')
      var cardsEl = document.getElementById('traffic-compare-cards')
      var periodEl = document.getElementById('traffic-compare-period')
      var canvas = document.getElementById('traffic-compare-chart')
      var metas = getSelectedMetas(selectEl)
      compareChart = destroyHistChart(compareChart)
      if (!statusEl) return
      if (metas.length < 2) {
        statusEl.textContent = 'حدد سيرفرين على الأقل من قائمة الخوادم.'
        if (cardsEl) cardsEl.innerHTML = ''
        return
      }
      var a = metas[0]
      var b = metas[1]
      var period = periodEl ? String(periodEl.value || 'month') : 'month'
      statusEl.textContent = 'جاري مقارنة ' + a.serverName + ' مع ' + b.serverName + '…'
      fetch(
        '/api/manager/traffic/compare-stats?serverIdA=' +
          encodeURIComponent(a.id) +
          '&serverIdB=' +
          encodeURIComponent(b.id) +
          '&' +
          buildPeriodQuery(period, compareFromEl, compareToEl),
        { credentials: 'same-origin', headers: { Accept: 'application/json' } }
      )
        .then(function (r) {
          if (!r.ok) throw new Error('compare failed')
          return r.json()
        })
        .then(function (payload) {
          var pa = payload.serverA && payload.serverA.period
          var pb = payload.serverB && payload.serverB.period
          var nameA = (payload.serverA && payload.serverA.overview && payload.serverA.overview.serverName) || a.serverName
          var nameB = (payload.serverB && payload.serverB.overview && payload.serverB.overview.serverName) || b.serverName
          if (cardsEl) {
            cardsEl.innerHTML = renderPeriodCard(nameA, pa) + renderPeriodCard(nameB, pb)
          }
          if (canvas && typeof Chart !== 'undefined') {
            compareChart = new Chart(canvas.getContext('2d'), {
              type: 'bar',
              data: {
                labels: [nameA, nameB],
                datasets: [
                  { label: 'ذروة الاستقبال', data: [toMbps(pa && pa.rxMaxBps), toMbps(pb && pb.rxMaxBps)], backgroundColor: 'rgba(15,118,110,0.9)', borderRadius: 6 },
                  { label: 'متوسط الاستقبال', data: [toMbps(pa && pa.rxAvgBps), toMbps(pb && pb.rxAvgBps)], backgroundColor: 'rgba(15,118,110,0.38)', borderRadius: 6 },
                  { label: 'ذروة الإرسال', data: [toMbps(pa && pa.txMaxBps), toMbps(pb && pb.txMaxBps)], backgroundColor: 'rgba(234,88,12,0.9)', borderRadius: 6 },
                  { label: 'متوسط الإرسال', data: [toMbps(pa && pa.txAvgBps), toMbps(pb && pb.txAvgBps)], backgroundColor: 'rgba(234,88,12,0.38)', borderRadius: 6 },
                ],
              },
              options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                  legend: { position: 'bottom' },
                  tooltip: {
                    callbacks: {
                      label: function (ctx) {
                        return ctx.dataset.label + ': ' + ctx.parsed.y + ' ميغابت/ث'
                      },
                    },
                  },
                },
                scales: { y: { beginAtZero: true, title: { display: true, text: 'ميغابت/ث' } } },
              },
            })
          }
          statusEl.textContent = 'مقارنة ' + periodLabelAr(period) + ' جاهزة.'
        })
        .catch(function () {
          statusEl.textContent = 'تعذر تحميل المقارنة.'
        })
    }
    function isLikelyPppoeName(name) {
      var n = String(name || '').toLowerCase()
      return n.indexOf('pppoe') >= 0 || n.indexOf('<pppoe-') >= 0
    }
    function renderServerHistChart(serverStatsList, period) {
      histServerChart = destroyHistChart(histServerChart)
      if (!histServerChartCanvas || typeof Chart === 'undefined') return
      var labels = []
      var rxAvg = [], rxMax = [], txAvg = [], txMax = []
      for (var i = 0; i < serverStatsList.length; i++) {
        var overview = serverStatsList[i]
        var periods = overview && overview.periods ? overview.periods : []
        var match = pickPeriodMatch(periods, period)
        labels.push(overview && overview.serverName ? overview.serverName : ('#' + (overview && overview.serverId)))
        rxAvg.push(toMbps(match && match.rxAvgBps))
        rxMax.push(toMbps(match && match.rxMaxBps))
        txAvg.push(toMbps(match && match.txAvgBps))
        txMax.push(toMbps(match && match.txMaxBps))
      }
      histServerChart = new Chart(histServerChartCanvas.getContext('2d'), {
        type: 'bar',
        data: {
          labels: labels,
          datasets: [
            {
              label: 'ذروة الاستقبال',
              data: rxMax,
              backgroundColor: 'rgba(15,118,110,0.9)',
              borderRadius: 6,
            },
            {
              label: 'متوسط الاستقبال',
              data: rxAvg,
              backgroundColor: 'rgba(15,118,110,0.38)',
              borderRadius: 6,
            },
            {
              label: 'ذروة الإرسال',
              data: txMax,
              backgroundColor: 'rgba(234,88,12,0.9)',
              borderRadius: 6,
            },
            {
              label: 'متوسط الإرسال',
              data: txAvg,
              backgroundColor: 'rgba(234,88,12,0.38)',
              borderRadius: 6,
            },
          ],
        },
        options: {
          responsive: true,
          maintainAspectRatio: false,
          interaction: { mode: 'index', intersect: false },
          plugins: {
            legend: { position: 'bottom' },
            tooltip: {
              callbacks: {
                label: function (ctx) {
                  return ctx.dataset.label + ': ' + ctx.parsed.y + ' ميغابت/ث'
                },
              },
            },
          },
          scales: {
            y: {
              beginAtZero: true,
              title: { display: true, text: 'ميغابت/ث' },
            },
          },
        },
      })
    }
    function renderIfaceHistChart(rows, multiServer) {
      histIfaceChart = destroyHistChart(histIfaceChart)
      if (!histIfaceChartCanvas || typeof Chart === 'undefined') return
      var filtered = (rows || []).filter(function (r) {
        if (!r || isLikelyPppoeName(r.interfaceName)) return false
        return (r.rxMaxBps || 0) > 0 || (r.txMaxBps || 0) > 0
      })
      filtered.sort(function (a, b) {
        return (b.rxMaxBps || 0) - (a.rxMaxBps || 0)
      })
      filtered = filtered.slice(0, 12)
      if (!filtered.length) {
        if (histIfaceNoteEl) {
          histIfaceNoteEl.textContent = 'لا توجد منافذ بحركة في هذه الفترة. إن كانت العينات جديدة فانتظر دقائق ثم حدّث.'
        }
        if (histIfaceChartWrap) histIfaceChartWrap.classList.add('d-none')
        return
      }
      if (histIfaceChartWrap) histIfaceChartWrap.classList.remove('d-none')
      if (histIfaceChartWrap) histIfaceChartWrap.style.height = Math.max(240, filtered.length * 46 + 72) + 'px'
      if (histIfaceNoteEl) {
        histIfaceNoteEl.textContent = 'كل شريط منفذ، والأطول هو الأكثر ازدحاماً في أعلى لحظة خلال الفترة. نعرض الذروة فقط حتى تسهل المقارنة، والمتوسط في الجدول أسفله.'
      }
      var labels = filtered.map(function (r) {
        var name = r.interfaceName || ''
        return multiServer ? ((r.serverName || '') + ' — ' + name) : name
      })
      histIfaceChart = new Chart(histIfaceChartCanvas.getContext('2d'), {
        type: 'bar',
        data: {
          labels: labels,
          datasets: [
            {
              label: 'ذروة الاستقبال',
              data: filtered.map(function (r) { return toMbps(r.rxMaxBps) }),
              backgroundColor: 'rgba(15,118,110,0.88)',
              borderRadius: 6,
              barPercentage: 0.72,
            },
            {
              label: 'ذروة الإرسال',
              data: filtered.map(function (r) { return toMbps(r.txMaxBps) }),
              backgroundColor: 'rgba(234,88,12,0.86)',
              borderRadius: 6,
              barPercentage: 0.72,
            },
          ],
        },
        options: {
          indexAxis: 'y',
          responsive: true,
          maintainAspectRatio: false,
          plugins: {
            legend: { position: 'bottom' },
            tooltip: {
              callbacks: {
                label: function (ctx) {
                  return ctx.dataset.label + ': ' + ctx.parsed.x + ' ميغابت/ث'
                },
              },
            },
          },
          scales: {
            x: {
              beginAtZero: true,
              title: { display: true, text: 'ميغابت/ث' },
            },
          },
        },
      })
    }
    function renderIfaceStatsTable(rows, multiServer) {
      if (!histIfaceWrapEl) return
      var usable = (rows || []).filter(function (r) {
        return r && !isLikelyPppoeName(r.interfaceName)
      })
      var withSignal = usable.filter(function (r) {
        return (r.rxMaxBps || 0) > 0 || (r.txMaxBps || 0) > 0
      })
      if (!usable.length) {
        histIfaceWrapEl.innerHTML =
          '<div class="text-muted small">لا توجد عينات منافذ لهذه الفترة بعد. يتم الجمع كل بضع دقائق للمنافذ الفعلية (بدون PPPoE).</div>'
        return
      }
      if (!withSignal.length) {
        histIfaceWrapEl.innerHTML =
          '<div class="alert alert-warning small mb-0">' +
          'ظهرت عينات لكن كل القيم 0 — غالباً من دورة القياس الأولى بعد إعادة التشغيل. انتظر 2–5 دقائق ثم اضغط «تحديث».' +
          '</div>'
        return
      }
      usable.sort(function (a, b) { return (b.rxMaxBps || 0) - (a.rxMaxBps || 0) })
      var html =
        '<table class="table table-sm table-hover align-middle tm-iface-stats-table mb-0">' +
        '<thead><tr>' +
        (multiServer ? '<th>السيرفر</th>' : '') +
        '<th>المنفذ</th><th>عينات</th>' +
        '<th>استقبال متوسط</th><th>استقبال ذروة</th><th>إرسال متوسط</th><th>إرسال ذروة</th>' +
        '</tr></thead><tbody>'
      for (var i = 0; i < usable.length; i++) {
        var r = usable[i]
        html += '<tr>'
        if (multiServer) html += '<td>' + escapeHtml(r.serverName || '') + '</td>'
        html +=
          '<td>' + escapeHtml(r.interfaceName || '') + '</td>' +
          '<td>' + (r.samples || 0) + '</td>' +
          '<td>' + escapeHtml(formatBps(r.rxAvgBps)) + '</td>' +
          '<td>' + escapeHtml(formatBps(r.rxMaxBps)) + '</td>' +
          '<td>' + escapeHtml(formatBps(r.txAvgBps)) + '</td>' +
          '<td>' + escapeHtml(formatBps(r.txMaxBps)) + '</td>' +
          '</tr>'
      }
      html += '</tbody></table>'
      histIfaceWrapEl.innerHTML = html
    }
    function loadHistoricalStats() {
      if (isClientPortal || !histStatusEl) return
      var metas = getSelectedMetas(selectEl)
      if (!metas.length) {
        clearHistoricalStats('اختر سيرفراً واحداً أو أكثر لعرض الإحصائيات.')
        return
      }
      var period = histPeriodEl ? String(histPeriodEl.value || 'month') : 'month'
      var token = ++histLoadToken
      histStatusEl.textContent = 'جاري تحميل إحصائيات ' + periodLabelAr(period) + '…'
      var serverIds = metas.map(function (m) { return m.id }).join(',')
      var spec = getEffectiveSourceSpec()
      var allInterfaces = !!(spec && spec.type === 'all')
      var ifaceKeys = []
      if (spec && spec.type === 'names' && spec.names) ifaceKeys = spec.names.slice()
      if (!spec) allInterfaces = true
      var periodQs = buildPeriodQuery(period, histFromEl, histToEl)
      var serverStatPromises = metas.map(function (m) {
        return fetch(
          '/api/manager/traffic/server-stats?serverId=' +
            encodeURIComponent(m.id) +
            '&' +
            periodQs,
          {
            credentials: 'same-origin',
            headers: { Accept: 'application/json' },
          }
        ).then(function (r) {
          if (!r.ok) throw new Error('server-stats failed')
          return r.json()
        })
      })
      var selectionQs =
        'serverIds=' + encodeURIComponent(serverIds) +
        '&' + periodQs +
        '&allInterfaces=' + (allInterfaces ? 'true' : 'false')
      if (!allInterfaces && ifaceKeys.length) {
        selectionQs += '&interfaces=' + encodeURIComponent(ifaceKeys.join(','))
      }
      var selectionPromise = fetch('/api/manager/traffic/selection-stats?' + selectionQs, {
        credentials: 'same-origin',
        headers: { Accept: 'application/json' },
      }).then(function (r) {
        if (!r.ok) throw new Error('selection-stats failed')
        return r.json()
      })
      Promise.all([Promise.all(serverStatPromises), selectionPromise])
        .then(function (parts) {
          if (token !== histLoadToken) return
          var serverStatsList = parts[0] || []
          var selection = parts[1] || {}
          renderServerHistChart(serverStatsList, period)
          renderTrendChart(serverStatsList, period)
          updateExportLink(serverIds, period)
          var cardsHtml = '<div class="tm-hist-period-grid">'
          for (var i = 0; i < serverStatsList.length; i++) {
            var overview = serverStatsList[i]
            var periods = overview && overview.periods ? overview.periods : []
            var match = pickPeriodMatch(periods, period)
            cardsHtml += renderPeriodCard(
              (overview && overview.serverName ? overview.serverName : 'سيرفر') + ' — إجمالي المنافذ',
              match
            )
          }
          cardsHtml += '</div>'
          if (histServerCardsEl) histServerCardsEl.innerHTML = cardsHtml
          if (histAggregateEl) {
            if (metas.length > 1 || (spec && (spec.type === 'names' || spec.type === 'all'))) {
              histAggregateEl.innerHTML =
                '<div class="tm-label mb-2">ملخص الاختيار الحالي (' +
                escapeHtml(periodLabelAr(period)) +
                ')</div><div class="tm-hist-period-grid">' +
                renderPeriodCard(
                  allInterfaces ? 'مجموع المنافذ الثابتة (بدون PPPoE)' : 'مجموع المنافذ المختارة',
                  selection,
                  'tm-hist-card-aggregate'
                ) +
                '</div>'
            } else {
              histAggregateEl.innerHTML = ''
            }
          }
          var ifaceRows = selection.interfaces || []
          renderIfaceHistChart(ifaceRows, metas.length > 1)
          renderIfaceStatsTable(ifaceRows, metas.length > 1)
          histStatusEl.textContent =
            'آخر تحديث للإحصائيات: ' +
            (selection.generatedAtUtcIso
              ? damascusDateTimeLabel(selection.generatedAtUtcIso)
              : damascusDateTimeLabel(new Date())) +
            ' — الفترة: ' +
            periodLabelAr(period)
        })
        .catch(function () {
          if (token !== histLoadToken) return
          histStatusEl.textContent = 'تعذر تحميل الإحصائيات التاريخية.'
          if (histIfaceWrapEl) {
            histIfaceWrapEl.innerHTML =
              '<div class="text-danger small">فشل طلب الإحصائيات. أعد المحاولة بعد قليل.</div>'
          }
        })
    }
    function scheduleHistoricalStats() {
      if (isClientPortal) return
      if (histDebounceTimer) clearTimeout(histDebounceTimer)
      histDebounceTimer = setTimeout(function () {
        histDebounceTimer = null
        loadHistoricalStats()
      }, 350)
    }
    function onChartSourceChanged() {
      if (ifaceAllEl && ifaceAllEl.checked && ifaceListEl) {
        var boxes = ifaceListEl.querySelectorAll('input[type="checkbox"][data-iface]')
        for (var b = 0; b < boxes.length; b++) {
          boxes[b].checked = false
        }
      }
      updateChartOverlay()
      saveCurrentSourcePreference()
      if (chartSampleTimer) {
        clearTimeout(chartSampleTimer)
        chartSampleTimer = null
      }
      pendingChartSample = null
      lastChartAppendAt = 0
      resetChartSeries(trafficChart, chartHistory)
      resetChartSeries(byteChart, byteChartHistory)
      resetChartSeries(packetChart, packetChartHistory)
      var spec = getEffectiveSourceSpec()
      updateActiveSourceName(spec)
      pushTrafficFocus()
      scheduleHistoricalStats()
      if (!getSelectedMetas(selectEl).length || !isChartSourceReady(spec) || !lastInterfaces.length) {
        clearLiveRates()
        updateTrafficInsights(0, 0, false)
        return
      }
      var agg = aggregateSelectedInterfaces(lastInterfaces, spec)
      var rxMbps = agg.rxBps / 1e6
      var txMbps = agg.txBps / 1e6
      setLiveValues(rxMbps, txMbps, agg.rxBytes, agg.txBytes)
      queueLiveChartSample(new Date().toISOString(), agg)
      updateTrafficInsights(rxMbps, txMbps, true)
    }
    if (ifaceAllEl && !hideIfaceUi) {
      ifaceAllEl.addEventListener('change', onChartSourceChanged)
    }
    if (ifaceListEl && !hideIfaceUi) {
      ifaceListEl.addEventListener('change', function (e) {
        var t = e.target
        if (t && t.getAttribute && t.getAttribute('data-iface') && ifaceAllEl) {
          ifaceAllEl.checked = false
        }
        onChartSourceChanged()
      })
    }
    if (ifaceSearchEl && !hideIfaceUi) {
      ifaceSearchEl.addEventListener('input', applyIfaceSearchFilter)
    }
    if (graphTogglesHostEl) {
      graphTogglesHostEl.addEventListener('click', function (e) {
        var target = e.target
        if (!target || !target.getAttribute) return
        var key = target.getAttribute('data-graph-toggle')
        if (!key) return
        var current = normalizeGraphVisibility(trafficPrefs.graphVisibility)
        current[key] = !current[key]
        trafficPrefs.graphVisibility = current
        saveTrafficPrefs(trafficPrefs)
        applyGraphVisibility()
      })
      applyGraphVisibility()
    }
    if (window.bootstrap && typeof window.bootstrap.Tooltip === 'function') {
      var tooltipTriggers = document.querySelectorAll('[data-bs-toggle="tooltip"]')
      for (var tt = 0; tt < tooltipTriggers.length; tt++) {
        window.bootstrap.Tooltip.getOrCreateInstance(tooltipTriggers[tt])
      }
    }
    // تم إلغاء ميزة إعادة التفضيلات والاختصار Shift+R من واجهة المدير.
    if (!isClientPortal) {
      selectEl.addEventListener('change', function () {
        syncServerChipsFromSelect()
        var metas = getSelectedMetas(selectEl)
        saveCurrentServerPreference(metas.length ? metas[0] : null)
        void startFor(metas)
        scheduleHistoricalStats()
      })
    }
    function applyServerSelectionAndReload() {
      var metas = getSelectedMetas(selectEl)
      saveCurrentServerPreference(metas.length ? metas[0] : null)
      void startFor(metas)
      scheduleHistoricalStats()
    }
    if (histPeriodEl) {
      histPeriodEl.addEventListener('change', function () {
        loadHistoricalStats()
      })
    }
    if (histRefreshEl) {
      histRefreshEl.addEventListener('click', function () {
        loadHistoricalStats()
      })
    }
    var ifaceKindBar = document.getElementById('traffic-iface-kinds')
    if (ifaceKindBar) {
      ifaceKindBar.addEventListener('click', function (e) {
        var btn = e.target && e.target.closest ? e.target.closest('[data-iface-kind]') : null
        if (!btn) return
        var buttons = ifaceKindBar.querySelectorAll('[data-iface-kind]')
        for (var i = 0; i < buttons.length; i++) {
          var on = buttons[i] === btn
          buttons[i].classList.toggle('is-active', on)
          buttons[i].setAttribute('aria-selected', on ? 'true' : 'false')
        }
        syncKindChrome()
        applyIfaceSearchFilter()
        if (btn.getAttribute('data-iface-kind') === 'subscriber') {
          var pppoeToggle = document.getElementById('traffic-include-pppoe')
          var countEl = document.querySelector('[data-kind-count="subscriber"]')
          var known = countEl ? parseInt(countEl.textContent, 10) || 0 : 0
          if (pppoeToggle && (!pppoeToggle.checked || known === 0)) {
            pppoeToggle.checked = true
            pppoeToggle.dispatchEvent(new Event('change'))
          }
        }
      })
    }
    var includePppoeToggle = document.getElementById('traffic-include-pppoe')
    if (includePppoeToggle) {
      includePppoeToggle.addEventListener('change', function () {
        var metas = getSelectedMetas(selectEl)
        if (ifaceHintEl && includePppoeToggle.checked) {
          ifaceHintEl.textContent =
            'جاري جلب جلسات PPPoE… قد يستغرق وقتاً على الأبراج المزدحمة.'
          ifaceHintEl.classList.remove('d-none')
        }
        void prefetchInterfaceCatalog(metas).then(function () {
          pushTrafficFocus()
        })
      })
    }
    var suggestUplinkBtn = document.getElementById('traffic-suggest-uplink')
    if (suggestUplinkBtn) {
      suggestUplinkBtn.addEventListener('click', function () {
        void tryApplySuggestedUplink(getSelectedMetas(selectEl))
      })
    }
    var tabHost = document.getElementById('traffic-main-tabs')
    if (tabHost) {
      tabHost.addEventListener('click', function (e) {
        var btn = e.target && e.target.closest ? e.target.closest('[data-traffic-tab]') : null
        if (!btn) return
        switchTrafficTab(btn.getAttribute('data-traffic-tab'))
      })
    }
    var compareRefresh = document.getElementById('traffic-compare-refresh')
    if (compareRefresh) {
      compareRefresh.addEventListener('click', loadCompareStats)
    }
    var comparePeriod = document.getElementById('traffic-compare-period')
    if (comparePeriod) {
      comparePeriod.addEventListener('change', loadCompareStats)
    }
    if (selectAllServersBtnEl && selectEl && !isClientPortal) {
      selectAllServersBtnEl.addEventListener('click', function () {
        for (var i = 0; i < selectEl.options.length; i++) {
          selectEl.options[i].selected = true
        }
        syncServerChipsFromSelect()
        applyServerSelectionAndReload()
      })
    }
    if (clearAllServersBtnEl && selectEl && !isClientPortal) {
      clearAllServersBtnEl.addEventListener('click', function () {
        for (var i = 0; i < selectEl.options.length; i++) {
          selectEl.options[i].selected = false
        }
        syncServerChipsFromSelect()
        applyServerSelectionAndReload()
      })
    }
    if (serverChipsEl && selectEl && !isClientPortal) {
      serverChipsEl.addEventListener('click', function (e) {
        var btn = e.target && e.target.closest ? e.target.closest('[data-server-id]') : null
        if (!btn) return
        var sid = btn.getAttribute('data-server-id')
        var currently = false
        for (var i = 0; i < selectEl.options.length; i++) {
          if (String(selectEl.options[i].value) === String(sid)) {
            currently = !!selectEl.options[i].selected
            break
          }
        }
        setServerSelectedById(sid, !currently)
        syncServerChipsFromSelect()
        applyServerSelectionAndReload()
      })
    }
    var liveWindowEl = document.getElementById('traffic-live-window')
    if (liveWindowEl) {
      liveWindowEl.addEventListener('click', function (e) {
        var btn = e.target && e.target.closest ? e.target.closest('[data-live-window]') : null
        if (!btn) return
        var buttons = liveWindowEl.querySelectorAll('[data-live-window]')
        for (var i = 0; i < buttons.length; i++) buttons[i].classList.remove('is-active')
        btn.classList.add('is-active')
        setLiveWindowSeconds(parseInt(btn.getAttribute('data-live-window'), 10) || 180)
      })
    }
    wirePeriodBar(
      document.getElementById('traffic-hist-period-bar'),
      histPeriodEl,
      histCustomRangeEl,
      function () { loadHistoricalStats() }
    )
    wirePeriodBar(
      document.getElementById('traffic-compare-period-bar'),
      document.getElementById('traffic-compare-period'),
      compareCustomRangeEl,
      function () { loadCompareStats() }
    )
    var histApplyCustom = document.getElementById('traffic-hist-apply-custom')
    if (histApplyCustom) {
      histApplyCustom.addEventListener('click', function () {
        if (histPeriodEl) histPeriodEl.value = 'custom'
        syncPeriodBar(document.getElementById('traffic-hist-period-bar'), histPeriodEl, histCustomRangeEl)
        loadHistoricalStats()
      })
    }
    var compareApplyCustom = document.getElementById('traffic-compare-apply-custom')
    if (compareApplyCustom) {
      compareApplyCustom.addEventListener('click', function () {
        var comparePeriodEl = document.getElementById('traffic-compare-period')
        if (comparePeriodEl) comparePeriodEl.value = 'custom'
        syncPeriodBar(document.getElementById('traffic-compare-period-bar'), comparePeriodEl, compareCustomRangeEl)
        loadCompareStats()
      })
    }
    if (opt.initialServerId != null && selectEl) {
      for (var si = 0; si < selectEl.options.length; si++) {
        selectEl.options[si].selected = String(selectEl.options[si].value) === String(opt.initialServerId)
      }
    } else if (trafficPrefs.lastServerId != null && !isClientPortal && selectEl) {
      for (var sj = 0; sj < selectEl.options.length; sj++) {
        selectEl.options[sj].selected = String(selectEl.options[sj].value) === String(trafficPrefs.lastServerId)
      }
    }
    if (!isClientPortal && !hideIfaceUi && opt.autoMatchUserName) {
      var focusName = String(opt.autoMatchUserName || '').trim()
      var kindBar = document.getElementById('traffic-iface-kinds')
      if (kindBar) {
        var kindButtons = kindBar.querySelectorAll('[data-iface-kind]')
        for (var kb = 0; kb < kindButtons.length; kb++) {
          var isSub = kindButtons[kb].getAttribute('data-iface-kind') === 'subscriber'
          kindButtons[kb].classList.toggle('is-active', isSub)
          kindButtons[kb].setAttribute('aria-selected', isSub ? 'true' : 'false')
        }
        syncKindChrome()
      }
      if (ifaceSearchEl && focusName) {
        ifaceSearchEl.value = focusName
        applyIfaceSearchFilter()
      }
      var pppoeToggle = document.getElementById('traffic-include-pppoe')
      if (pppoeToggle && !pppoeToggle.checked) {
        pppoeToggle.checked = true
        pppoeToggle.dispatchEvent(new Event('change'))
      }
    }
    syncServerChipsFromSelect()
    updateChartOverlay()
    updateActiveSourceName(getEffectiveSourceSpec())
    updateInterfaceKpis([])
    var initial = getSelectedMetas(selectEl)
    saveCurrentServerPreference(initial.length ? initial[0] : null)
    void startFor(initial)
    scheduleHistoricalStats()
    return {
      stop: function () {
        return stopCurrent()
      },
    }
  }
})()
