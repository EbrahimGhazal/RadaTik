/**
 * Clients operational list: drawer actions (no row dropdown), toolbar, skip DataTables.
 */
(function () {
  'use strict';

  function pageRoot() {
    return document.querySelector('.radtk-page-clients-index.clients-ops-mode');
  }

  function textOf(el) {
    return (el && (el.textContent || '').trim()) || '—';
  }

  function cell(row, col) {
    return row.querySelector('td[data-col="' + col + '"]');
  }

  function cleanCopyText(raw) {
    var text = String(raw || '').replace(/\s+/g, ' ').trim();
    if (!text || text === '-' || text === '—') return '';
    return text;
  }

  function setField(drawer, key, value, opts) {
    var el = drawer.querySelector('[data-drawer-field="' + key + '"]');
    if (!el) return;
    var display = (value && String(value).trim()) ? String(value).trim() : '—';
    el.textContent = display;
    var card = el.closest('[data-copy-field]');
    if (card) {
      var copyVal = cleanCopyText((opts && opts.copyValue != null) ? opts.copyValue : display);
      card.dataset.copyValue = copyVal;
      card.disabled = !copyVal;
      card.classList.toggle('is-empty', !copyVal);
      card.classList.remove('is-online', 'is-offline', 'is-pending', 'is-warn', 'is-danger', 'is-copied');
      if (opts && opts.tone) card.classList.add(opts.tone);
    }
  }

  function showCopyToast(message) {
    var toast = document.getElementById('clientsOpsCopyToast');
    if (!toast) return;
    toast.textContent = message || 'تم النسخ';
    toast.hidden = false;
    clearTimeout(showCopyToast._timer);
    showCopyToast._timer = setTimeout(function () {
      toast.hidden = true;
    }, 1400);
  }

  function copyText(text) {
    if (!text) return Promise.reject();
    if (navigator.clipboard && navigator.clipboard.writeText) {
      return navigator.clipboard.writeText(text);
    }
    return new Promise(function (resolve, reject) {
      var ta = document.createElement('textarea');
      ta.value = text;
      ta.setAttribute('readonly', '');
      ta.style.position = 'fixed';
      ta.style.opacity = '0';
      document.body.appendChild(ta);
      ta.select();
      try {
        if (document.execCommand('copy')) resolve();
        else reject();
      } catch (err) {
        reject(err);
      } finally {
        document.body.removeChild(ta);
      }
    });
  }

  function connectionTone(label) {
    var t = String(label || '');
    if (t.indexOf('متصل') >= 0 && t.indexOf('غير') < 0) return 'is-online';
    if (t.indexOf('جاري') >= 0 || t.indexOf('انتظار') >= 0 || t.indexOf('قيد') >= 0) return 'is-pending';
    if (t.indexOf('غير') >= 0 || t === '-') return 'is-offline';
    return '';
  }

  function remainingTone(label) {
    var t = String(label || '');
    if (/منته|منتهي|سالب/.test(t)) return 'is-danger';
    if (/ساعة|دق/.test(t)) return 'is-warn';
    var num = parseInt((t.match(/-?\d+/) || [])[0], 10);
    if (!isNaN(num)) {
      if (num <= 0) return 'is-danger';
      if (num <= 3) return 'is-warn';
    }
    return '';
  }

  function addActionButton(host, opts) {
    var el = document.createElement(opts.href ? 'a' : 'button');
    if (opts.href) {
      el.href = opts.href;
    } else {
      el.type = 'button';
    }
    el.className = opts.className || 'btn btn-sm btn-outline-secondary';
    el.innerHTML = opts.html;
    if (opts.onClick) el.addEventListener('click', opts.onClick);
    if (opts.attrs) {
      Object.keys(opts.attrs).forEach(function (k) {
        el.setAttribute(k, opts.attrs[k]);
      });
    }
    host.appendChild(el);
    return el;
  }

  function setDrawerScrollLock(locked) {
    document.documentElement.classList.toggle('clients-ops-drawer-open', !!locked);
    document.body.classList.toggle('clients-ops-drawer-open', !!locked);
  }

  function closeDrawer() {
    var drawer = document.getElementById('clientsOpsDrawer');
    if (!drawer) return;
    drawer.classList.remove('is-open');
    drawer.setAttribute('aria-hidden', 'true');
    setDrawerScrollLock(false);
    document.querySelectorAll('tr.client-row.is-drawer-open').forEach(function (r) {
      r.classList.remove('is-drawer-open');
    });
  }

  function ensureDrawerOnBody(drawer) {
    if (!drawer || drawer.parentElement === document.body) return;
    document.body.appendChild(drawer);
  }

  function openDrawer(row) {
    var drawer = document.getElementById('clientsOpsDrawer');
    if (!drawer || !row) return;
    ensureDrawerOnBody(drawer);

    document.querySelectorAll('tr.client-row.is-drawer-open').forEach(function (r) {
      r.classList.remove('is-drawer-open');
    });
    row.classList.add('is-drawer-open');

    var name = row.getAttribute('data-client-name') || textOf(cell(row, 'fullName'));
    var user = row.getAttribute('data-username') || '';
    document.getElementById('clientsOpsDrawerTitle').textContent = name;
    document.getElementById('clientsOpsDrawerSub').textContent = user
      ? ('حساب MikroTik: ' + user)
      : 'بدون حساب سيرفر';

    var phone = row.getAttribute('data-phone');
    if (!phone) {
      phone = textOf(cell(row, 'phone')).replace(/[^\d+]/g, '');
    }
    setField(drawer, 'phone', phone);
    var accountVal = user || textOf(cell(row, 'serverAccount'));
    setField(drawer, 'account', accountVal, { copyValue: user || cleanCopyText(accountVal) });
    setField(drawer, 'dbAccount', textOf(cell(row, 'dbAccount')));
    var speedEl = cell(row, 'speed');
    var speedBadge = speedEl && speedEl.querySelector('.speed-value');
    setField(drawer, 'speed', speedBadge ? textOf(speedBadge) : textOf(speedEl));
    setField(drawer, 'server', textOf(cell(row, 'server')));
    var connEl = cell(row, 'connection');
    var connTitle = connEl && connEl.querySelector('[title]');
    var connLabel = connTitle ? connTitle.getAttribute('title') : textOf(connEl);
    setField(drawer, 'connection', connLabel, { tone: connectionTone(connLabel) });
    setField(drawer, 'startDate', textOf(cell(row, 'startDate')));
    var endCell = cell(row, 'endDate');
    var endPrimary = endCell && endCell.querySelector('.client-validity-end');
    setField(drawer, 'endDate', endPrimary ? textOf(endPrimary) : textOf(endCell));
    var remainingVal = textOf(cell(row, 'remainingDays'));
    setField(drawer, 'remaining', remainingVal, { tone: remainingTone(remainingVal) });
    setField(drawer, 'lastRenewal', textOf(cell(row, 'lastRenewal')));
    var locCell = cell(row, 'location');
    var locPrimary = locCell && locCell.querySelector('.client-site-cell > span');
    setField(drawer, 'location', locPrimary ? textOf(locPrimary) : textOf(locCell));
    setField(drawer, 'building', textOf(cell(row, 'building')));
    setField(drawer, 'floor', textOf(cell(row, 'floor')));
    setField(drawer, 'power', textOf(cell(row, 'powerSource')));
    setField(drawer, 'receiver', textOf(cell(row, 'receiver')));
    setField(drawer, 'sender', textOf(cell(row, 'sender')));

    var tempBanner = document.getElementById('clientsOpsTempSpeedBanner');
    var tempUntil = document.getElementById('clientsOpsTempSpeedUntil');
    var recurringBanner = document.getElementById('clientsOpsRecurringSpeedBanner');
    var recurringInfo = document.getElementById('clientsOpsRecurringSpeedInfo');
    var id = row.getAttribute('data-client-id');
    var tempInfo = (window.__clientsTempSpeedMap && id)
      ? window.__clientsTempSpeedMap[String(id)]
      : null;
    var recurringItem = (window.__clientsRecurringSpeedMap && id)
      ? window.__clientsRecurringSpeedMap[String(id)]
      : null;
    if (tempBanner) {
      if (tempInfo) {
        tempBanner.hidden = false;
        if (tempUntil) {
          tempUntil.textContent = (tempInfo.temporaryProfileName || 'بروفايل مؤقت')
            + ' — حتى '
            + (tempInfo.endsAtDisplay || tempInfo.endsAt || '—');
        }
      } else {
        tempBanner.hidden = true;
      }
    }
    if (recurringBanner) {
      if (recurringItem) {
        recurringBanner.hidden = false;
        if (recurringInfo) {
          recurringInfo.textContent = (recurringItem.scheduledProfileName || 'بروفايل')
            + ' · ' + (recurringItem.daysDisplay || '')
            + ' · ' + (recurringItem.windowDisplay || '')
            + (recurringItem.isCurrentlyApplied ? ' · مطبّق الآن' : '')
            + ' · حتى ' + (recurringItem.validToDisplay || recurringItem.validTo || '—');
        }
      } else {
        recurringBanner.hidden = true;
      }
    }

    var actions = document.getElementById('clientsOpsDrawerActions');
    actions.innerHTML = '';
    var detailsUrl = row.getAttribute('data-details-url');
    var detailsLink = row.querySelector('.js-ops-details-link');
    if (detailsLink && detailsLink.getAttribute('href')) {
      detailsUrl = detailsLink.getAttribute('href');
    }

    actions.className = 'clients-ops-drawer__actions clients-ops-drawer__actions--compact';

    if (detailsUrl) {
      addActionButton(actions, {
        href: detailsUrl,
        className: 'clients-ops-act clients-ops-act--primary',
        html: '<i class="fas fa-eye"></i><span>تفاصيل</span>',
        attrs: { title: 'تفاصيل' }
      });
    }

    var editLink = row.querySelector('.js-ops-edit-link');
    if (editLink && editLink.getAttribute('href')) {
      addActionButton(actions, {
        href: editLink.getAttribute('href'),
        className: 'clients-ops-act clients-ops-act--warn',
        html: '<i class="fas fa-edit"></i><span>تعديل</span>',
        attrs: { title: 'تعديل' }
      });
    }

    var renewForm = row.querySelector('.js-renew-form');
    if (renewForm) {
      addActionButton(actions, {
        className: 'clients-ops-act clients-ops-act--ok',
        html: '<i class="fas fa-sync-alt"></i><span>تجديد</span>',
        attrs: { title: 'تجديد شهر' },
        onClick: function () {
          renewForm.requestSubmit();
        }
      });
    }

    var copyBtn = row.querySelector('.js-copy-cred');
    if (id && (copyBtn || user)) {
      addActionButton(actions, {
        className: 'clients-ops-act clients-ops-act--copy js-copy-cred',
        html: '<i class="fas fa-copy"></i><span>نسخ</span>',
        attrs: {
          title: 'نسخ MikroTik',
          'data-copy-mode': (copyBtn && copyBtn.getAttribute('data-copy-mode')) || 'user',
          'data-client-id': id
        }
      });
    }

    var syncForm = row.querySelector('.js-sync-form');
    if (syncForm) {
      addActionButton(actions, {
        className: 'clients-ops-act clients-ops-act--ghost',
        html: '<i class="fas fa-cloud-upload-alt"></i><span>مزامنة</span>',
        attrs: { title: 'مزامنة MikroTik' },
        onClick: function () {
          syncForm.requestSubmit();
        }
      });
    }

    var freezeForm = row.querySelector('.js-freeze-action-form');
    if (freezeForm) {
      addActionButton(actions, {
        className: 'clients-ops-act clients-ops-act--ghost',
        html: '<i class="fas fa-pause"></i><span>تجميد</span>',
        attrs: { title: 'تجميد' },
        onClick: function () {
          freezeForm.requestSubmit();
        }
      });
    }

    var canRevealPasswords = !!row.querySelector('.js-ops-reveal-passwords');
    if (detailsUrl && canRevealPasswords) {
      addActionButton(actions, {
        href: detailsUrl + (detailsUrl.indexOf('#') >= 0 ? '' : '#passwords'),
        className: 'clients-ops-act clients-ops-act--ghost',
        html: '<i class="fas fa-key"></i><span>كلمات</span>',
        attrs: { title: 'كشف كلمات السر' }
      });
    }

    var deleteForm = row.querySelector('.js-delete-form');
    if (deleteForm) {
      addActionButton(actions, {
        className: 'clients-ops-act clients-ops-act--danger',
        html: '<i class="fas fa-trash"></i><span>حذف</span>',
        attrs: { title: 'حذف' },
        onClick: function () {
          deleteForm.requestSubmit();
        }
      });
    }

    drawer.classList.add('is-open');
    drawer.setAttribute('aria-hidden', 'false');
    setDrawerScrollLock(true);
  }

  function syncSegments(filterType) {
    document.querySelectorAll('.clients-ops-seg.is-filter').forEach(function (btn) {
      btn.classList.toggle('is-active', btn.getAttribute('data-filter') === String(filterType));
    });
    var customOfflineBtn = document.getElementById('clientsOfflineCustomBtn');
    if (customOfflineBtn) {
      customOfflineBtn.classList.toggle('is-active', String(filterType) === 'offlineN');
    }
    document.querySelectorAll('.stat-item.is-filter, .filter-btn').forEach(function (btn) {
      btn.classList.toggle('active', btn.getAttribute('data-filter') === String(filterType));
    });
  }

  function setOpsRowVisible(row, visible) {
    if (!row) return;
    row.classList.toggle('clients-ops-filter-hide', !visible);
    row.classList.toggle('is-card-hidden', !visible);
    row.classList.remove('clients-ops-row-deferred');
    if (visible) {
      row.removeAttribute('hidden');
      row.style.removeProperty('display');
    } else {
      row.setAttribute('hidden', '');
      row.style.setProperty('display', 'none', 'important');
    }
  }

  function readOfflineDays(row) {
    var raw = row.getAttribute('data-offline-days');
    if (raw === null || raw === '') return null;
    var n = parseInt(raw, 10);
    return isFinite(n) ? n : null;
  }

  function rowMatchesOpsStatus(row, filterType) {
    var isActive = row.getAttribute('data-active') === 'true';
    var isConnected = row.getAttribute('data-connected') === 'true';
    var isDuplicate = row.getAttribute('data-duplicate') === 'true';
    var isVip = row.getAttribute('data-vip') === 'true';
    var isNewThisMonth = row.getAttribute('data-new-this-month') === 'true';
    var isOverdueInstallation = row.getAttribute('data-overdue-installation') === 'true';
    var offlineDays = readOfflineDays(row);
    var offlineN = Number(window.currentOfflineDaysMin || 5) || 5;

    switch (String(filterType || 'all')) {
      case 'active': return isActive;
      case 'inactive': return !isActive;
      case 'connected': return isConnected;
      case 'disconnected': return isActive && !isConnected;
      case 'offline1': return isActive && !isConnected && offlineDays !== null && offlineDays >= 1;
      case 'offline2': return isActive && !isConnected && offlineDays !== null && offlineDays >= 2;
      case 'offline3': return isActive && !isConnected && offlineDays !== null && offlineDays >= 3;
      case 'offlineN': return isActive && !isConnected && offlineDays !== null && offlineDays >= offlineN;
      case 'offlineUnknown':
        return isActive && !isConnected && offlineDays === null
          && !(row.getAttribute('data-last-seen-utc') || '').trim();
      case 'duplicate': return isDuplicate;
      case 'vip': return isVip;
      case 'newThisMonth':
      case 'newthismonth': return isNewThisMonth;
      case 'overdueInstallation':
      case 'overdueinstallation': return isOverdueInstallation;
      default: return true;
    }
  }

  function rowMatchesOpsServer(row, serverId) {
    var sid = String(serverId || '').trim();
    if (!sid) return true;
    var home = String(row.getAttribute('data-server-id') || '').trim();
    var serving = String(row.getAttribute('data-serving-server-id') || '').trim();
    return home === sid || serving === sid;
  }

  function rowMatchesOpsReceiver(row, receiverId) {
    var rid = String(receiverId || '').trim();
    if (!rid) return true;
    return String(row.getAttribute('data-receiver-id') || '').trim() === rid;
  }

  function rowMatchesOpsSearch(row) {
    var q = String(window.clientsCardSearchQuery || '').trim().toLowerCase();
    if (!q) return true;
    var hay = String(
      row.getAttribute('data-search')
      || row.getAttribute('data-client-name')
      || row.textContent
      || ''
    ).toLowerCase();
    return hay.indexOf(q) !== -1;
  }

  /**
   * تحديث حالة الفلتر في الواجهة والرابط. النتائج نفسها تُجلب من الخادم على كامل السجلات.
   */
  function applyOpsStatusFilter(filterType) {
    var type = String(filterType || 'all');
    window.currentFilter = type;
    try { currentFilter = type; } catch (err) { /* ignore */ }
    syncSegments(type);

    var serverId = window.currentServerId || '';
    var receiverId = window.currentReceiverId || '';

    try {
      var url = new URL(window.location.href);
      if (!type || type === 'all') url.searchParams.delete('status');
      else url.searchParams.set('status', type);
      var q = String(window.clientsCardSearchQuery || '').trim();
      if (!q) url.searchParams.delete('q');
      else url.searchParams.set('q', q);
      if (type === 'offlineN') {
        url.searchParams.set('offlineDays', String(window.currentOfflineDaysMin || 5));
      } else {
        url.searchParams.delete('offlineDays');
      }
      if (!serverId) url.searchParams.delete('serverId');
      else url.searchParams.set('serverId', serverId);
      if (!receiverId) {
        url.searchParams.delete('receiverId');
        url.searchParams.delete('receiverName');
      } else {
        url.searchParams.set('receiverId', receiverId);
        var receiverName = String(window.currentReceiverName || '').trim();
        if (receiverName) url.searchParams.set('receiverName', receiverName);
      }
      window.history.replaceState({}, '', url.pathname + url.search + url.hash);
    } catch (e) { /* ignore */ }

    if (typeof window.syncReceiverFilterHint === 'function') {
      window.syncReceiverFilterHint();
    }

    var chipLabel = document.getElementById('clientsActiveFilterLabel');
    if (chipLabel) {
      var labels = {
        all: 'الكل', active: 'نشط', inactive: 'معطل', connected: 'متصل',
        disconnected: 'غير متصل', offline1: 'انقطاع > يوم', offline2: 'انقطاع > يومين',
        offline3: 'انقطاع > 3 أيام', offlineN: 'انقطاع مخصص', offlineUnknown: 'انقطاع غير مرصود',
        duplicate: 'متعدد السيرفرات', vip: 'VIP', newThisMonth: 'جدد الشهر',
        overdueInstallation: 'تركيبات متأخرة'
      };
      chipLabel.textContent = labels[type] || labels.all;
    }

    syncOpsCounts();
    return 0;
  }

  function runOpsFilter(filterType) {
    var type = String(filterType || 'all');
    window.currentFilter = type;
    try { currentFilter = type; } catch (err) { /* ignore */ }
    syncSegments(type);
    applyOpsStatusFilter(type);
    if (typeof window.clientsOpsReloadPage === 'function') {
      window.clientsOpsReloadPage({ resetPage: true });
    }
  }

  function syncOpsCounts() {
    var visible = 0;
    var selectedVisible = 0;
    var selectedAll = 0;
    document.querySelectorAll('#clientsTable tbody tr.client-row').forEach(function (row) {
      var chk = row.querySelector('.client-select-check');
      var isChecked = !!(chk && chk.checked);
      if (isChecked) selectedAll += 1;
      if (row.style.display === 'none'
        || row.classList.contains('is-card-hidden')
        || row.classList.contains('clients-ops-filter-hide')
        || row.hasAttribute('hidden')) {
        return;
      }
      visible += 1;
      if (isChecked) selectedVisible += 1;
    });
    // اعرض إجمالي المحدد (حتى لو صفوف مخفية بالفلتر) ليطابق شريط الإجراءات
    var selected = selectedAll > 0 ? selectedAll : selectedVisible;
    var v = document.getElementById('clientsVisibleCountOps');
    if (v) {
      var tbody = document.getElementById('clientsIndexTbody');
      var matched = tbody ? Number(tbody.getAttribute('data-matched-count') || 0) : 0;
      v.textContent = String(matched > 0 ? matched : visible);
    }
    var legacy = document.getElementById('clientsVisibleCount');
    if (legacy) legacy.textContent = String(visible);
    var s = document.getElementById('clientsSelectedCountOps');
    var wrap = document.getElementById('clientsSelectedCountOpsWrap');
    if (s) s.textContent = String(selected);
    if (wrap) wrap.hidden = selected === 0;
    var legacySelected = document.getElementById('clientsSelectedCount');
    var legacySelectedChip = document.getElementById('clientsSelectedCountChip');
    if (legacySelected) legacySelected.textContent = String(selected);
    if (legacySelectedChip) legacySelectedChip.hidden = selected === 0;
  }

  var SORT_STORAGE_KEY = 'clients.ops.sort.v1';
  var NUMERIC_SORT_COLS = {
    speed: true,
    duplicate: true,
    status: true,
    connection: true,
    remainingDays: true
  };
  var currentSort = { col: 'createdDate', dir: 'desc' };

  function readSavedSort() {
    try {
      var raw = localStorage.getItem(SORT_STORAGE_KEY);
      if (!raw) return null;
      var parsed = JSON.parse(raw);
      if (!parsed || !parsed.col) return null;
      return {
        col: String(parsed.col),
        dir: parsed.dir === 'asc' ? 'asc' : 'desc'
      };
    } catch (err) {
      return null;
    }
  }

  function saveSort() {
    try {
      localStorage.setItem(SORT_STORAGE_KEY, JSON.stringify(currentSort));
    } catch (err) { /* ignore */ }
  }

  function attr(row, name) {
    return (row.getAttribute(name) || '').trim();
  }

  function sortKey(row, col) {
    switch (col) {
      case 'fullName':
        return { type: 'text', value: attr(row, 'data-client-name') };
      case 'phone':
        return { type: 'text', value: attr(row, 'data-phone') };
      case 'receiver':
        return { type: 'text', value: attr(row, 'data-receiver') };
      case 'sender':
        return { type: 'text', value: attr(row, 'data-sender') };
      case 'speed':
        return { type: 'num', value: parseFloat(attr(row, 'data-speed')) || 0 };
      case 'server':
        return { type: 'text', value: attr(row, 'data-server-name') };
      case 'serverAccount':
        return { type: 'text', value: attr(row, 'data-username') };
      case 'duplicate':
        return { type: 'num', value: attr(row, 'data-duplicate') === 'true' ? 1 : 0 };
      case 'dbAccount':
        return { type: 'text', value: attr(row, 'data-db-account') };
      case 'startDate':
        return { type: 'text', value: attr(row, 'data-start') };
      case 'endDate':
      case 'remainingDays':
        return { type: 'text', value: attr(row, 'data-end') };
      case 'lastRenewal':
        return { type: 'text', value: attr(row, 'data-renewal') };
      case 'location':
        return { type: 'text', value: attr(row, 'data-location') };
      case 'building':
        return { type: 'text', value: attr(row, 'data-building') };
      case 'floor':
        return { type: 'text', value: attr(row, 'data-floor') };
      case 'powerSource':
        return { type: 'text', value: attr(row, 'data-power') };
      case 'status':
        return { type: 'num', value: parseInt(attr(row, 'data-status-rank'), 10) || 0 };
      case 'connection': {
        var rank = parseInt(attr(row, 'data-connection-rank'), 10);
        if (isNaN(rank)) rank = -1;
        var offline = parseFloat(attr(row, 'data-offline-days'));
        if (isNaN(offline)) offline = 0;
        // connected first when desc; among disconnected, longer offline first when desc
        return { type: 'num', value: rank * 1e6 + offline };
      }
      case 'tempSpeed':
        return { type: 'num', value: attr(row, 'data-temp-speed') === '1' ? 1 : 0 };
      case 'recurringSpeed':
        return { type: 'num', value: attr(row, 'data-recurring-speed') === '1' ? 1 : 0 };
      case 'courtesyExtend':
        return { type: 'text', value: attr(row, 'data-courtesy-extend') };
      case 'courtesyEligible':
        // القابل للتمديد أولاً عند الترتيب التنازلي
        return { type: 'num', value: attr(row, 'data-courtesy-used-month') === 'true' ? 0 : 1 };
      case 'vip':
        return { type: 'num', value: attr(row, 'data-vip') === 'true' ? 1 : 0 };
      case 'createdDate':
        return { type: 'text', value: attr(row, 'data-created-sort') || attr(row, 'data-created') };
      default:
        return { type: 'text', value: '' };
    }
  }

  function compareSortKeys(a, b, dir) {
    var emptyA = a.type === 'text' ? !a.value : false;
    var emptyB = b.type === 'text' ? !b.value : false;
    if (emptyA && emptyB) return 0;
    if (emptyA) return 1;
    if (emptyB) return -1;

    var cmp = 0;
    if (a.type === 'num' && b.type === 'num') {
      cmp = a.value === b.value ? 0 : (a.value < b.value ? -1 : 1);
    } else {
      cmp = String(a.value).localeCompare(String(b.value), 'ar', {
        numeric: true,
        sensitivity: 'base'
      });
    }
    return dir === 'asc' ? cmp : -cmp;
  }

  function applySort(col, dir, opts) {
    if (!col) return;
    currentSort = { col: col, dir: dir === 'asc' ? 'asc' : 'desc' };
    if (!opts || opts.persist !== false) saveSort();

    updateSortUi();
    if (!opts || opts.reload !== false) {
      if (typeof window.clientsOpsReloadPage === 'function') {
        window.clientsOpsReloadPage({ resetPage: true });
      }
    }
    syncOpsCounts();
  }

  function syncBulkSortUi() {
    var bar = document.getElementById('clientsBulkActionsBar');
    if (!bar) return;
    bar.querySelectorAll('.clients-bulk-icon-btn[data-sort-col]').forEach(function (btn) {
      var col = btn.getAttribute('data-sort-col');
      var active = col === currentSort.col;
      btn.classList.toggle('is-sort-active', active);
    });
  }

  function updateSortUi() {
    var isAsc = currentSort.dir === 'asc';
    var dirHtml = isAsc
      ? '<i class="fas fa-sort-amount-up" aria-hidden="true"></i><span>تصاعدي</span>'
      : '<i class="fas fa-sort-amount-down" aria-hidden="true"></i><span>تنازلي</span>';
    var dirTitle = isAsc ? 'تصاعدي — انقر للتنازل' : 'تنازلي — انقر للتصاعد';

    ['clientsOpsSortCol', 'clientsOpsSortColMore'].forEach(function (id) {
      var colSel = document.getElementById(id);
      if (colSel && colSel.value !== currentSort.col) {
        var hasOpt = Array.prototype.some.call(colSel.options || [], function (o) { return o.value === currentSort.col; });
        if (hasOpt) colSel.value = currentSort.col;
      }
    });
    ['clientsOpsSortDir', 'clientsOpsSortDirMore'].forEach(function (id) {
      var dirBtn = document.getElementById(id);
      if (!dirBtn) return;
      dirBtn.setAttribute('data-dir', currentSort.dir);
      dirBtn.title = dirTitle;
      dirBtn.setAttribute('aria-label', dirTitle);
      dirBtn.innerHTML = dirHtml;
    });

    document.querySelectorAll('#clientsTable thead th.clients-sortable').forEach(function (th) {
      var col = th.getAttribute('data-col');
      var active = col === currentSort.col;
      th.classList.toggle('is-sorted', active);
      th.classList.toggle('is-sorted-asc', active && currentSort.dir === 'asc');
      th.classList.toggle('is-sorted-desc', active && currentSort.dir === 'desc');
      th.setAttribute('aria-sort', active
        ? (currentSort.dir === 'asc' ? 'ascending' : 'descending')
        : 'none');
    });
    syncBulkSortUi();
  }

  function scheduleInitialSort() {
    var saved = readSavedSort();
    if (saved) currentSort = saved;
    updateSortUi();
    var needsReload = currentSort.col !== 'createdDate' || currentSort.dir !== 'desc';
    if (needsReload && typeof window.clientsOpsReloadPage === 'function') {
      window.clientsOpsReloadPage({ resetPage: false });
    }
  }

  function initBulkBarSort() {
    var bar = document.getElementById('clientsBulkActionsBar');
    if (!bar) return;
    bar.addEventListener('click', function (e) {
      var target = e.target;
      if (!(target instanceof Element)) return;
      var btn = target.closest('.clients-bulk-icon-btn[data-sort-col]');
      if (!btn || !bar.contains(btn)) return;

      var sortMode = bar.classList.contains('is-empty') || btn.getAttribute('data-sort-mode') === '1' || e.altKey;
      if (!sortMode) return;

      e.preventDefault();
      e.stopPropagation();
      e.stopImmediatePropagation();

      var col = btn.getAttribute('data-sort-col');
      if (!col) return;
      var preferred = btn.getAttribute('data-sort-dir') === 'asc' ? 'asc' : 'desc';
      var nextDir = currentSort.col === col
        ? (currentSort.dir === 'asc' ? 'desc' : 'asc')
        : preferred;
      applySort(col, nextDir);
    }, true);
  }

  function initSort() {
    var saved = readSavedSort();
    if (saved) {
      currentSort = saved;
    } else {
      try {
        var status = new URLSearchParams(window.location.search).get('status') || '';
        if (status === 'disconnected' || status.indexOf('offline') === 0) {
          currentSort = { col: 'connection', dir: 'desc' };
        }
      } catch (err) { /* ignore */ }
    }

    var colSel = document.getElementById('clientsOpsSortCol');
    var dirBtn = document.getElementById('clientsOpsSortDir');
    if (colSel) {
      colSel.value = currentSort.col;
      colSel.addEventListener('change', function () {
        applySort(colSel.value || 'createdDate', currentSort.dir);
      });
    }
    if (dirBtn) {
      dirBtn.addEventListener('click', function () {
        applySort(currentSort.col, currentSort.dir === 'asc' ? 'desc' : 'asc');
      });
    }

    var colMore = document.getElementById('clientsOpsSortColMore');
    var dirMore = document.getElementById('clientsOpsSortDirMore');
    if (colMore) {
      colMore.addEventListener('change', function () {
        applySort(colMore.value || 'createdDate', currentSort.dir);
      });
    }
    if (dirMore) {
      dirMore.addEventListener('click', function () {
        applySort(currentSort.col, currentSort.dir === 'asc' ? 'desc' : 'asc');
      });
    }

    var table = document.getElementById('clientsTable');
    if (table) {
      table.addEventListener('click', function (e) {
        var target = e.target;
        if (!(target instanceof Element)) return;
        var th = target.closest('th.clients-sortable[data-sortable="1"]');
        if (!th || !table.contains(th)) return;
        e.preventDefault();
        e.stopPropagation();
        var col = th.getAttribute('data-col');
        if (!col) return;
        var nextDir = (currentSort.col === col && currentSort.dir === 'asc') ? 'desc' : 'asc';
        // التواريخ والسرعة والمتبقي: أول نقرة تنازلي أوضح تشغيلياً
        if (currentSort.col !== col && (NUMERIC_SORT_COLS[col] || col === 'endDate' || col === 'startDate' || col === 'lastRenewal' || col === 'createdDate' || col === 'connection')) {
          nextDir = 'desc';
        } else if (currentSort.col !== col) {
          nextDir = 'asc';
        }
        applySort(col, nextDir);
      });
    }

    initBulkBarSort();
    updateSortUi();
    scheduleInitialSort();
  }

  function initToolbar() {
    var search = document.getElementById('clientsOpsSearchInput');
    var clear = document.getElementById('clientsOpsSearchClear');
    var server = document.getElementById('clientsOpsServerFilter');

    if (search) {
      var timer = null;
      search.addEventListener('input', function () {
        var value = search.value || '';
        if (clear) clear.hidden = !value.trim();
        clearTimeout(timer);
        timer = setTimeout(function () {
          window.clientsCardSearchQuery = value;
          try { clientsCardSearchQuery = value; } catch (err) { /* ignore */ }
          runOpsFilter(window.currentFilter || 'all');
        }, 220);
      });
    }
    if (clear && search) {
      clear.addEventListener('click', function () {
        search.value = '';
        clear.hidden = true;
        window.clientsCardSearchQuery = '';
        try { clientsCardSearchQuery = ''; } catch (err2) { /* ignore */ }
        runOpsFilter(window.currentFilter || 'all');
        search.focus();
      });
    }
    if (server) {
      server.addEventListener('change', function () {
        window.currentServerId = server.value || '';
        try { currentServerId = window.currentServerId; } catch (err3) { /* ignore */ }
        runOpsFilter(window.currentFilter || 'all');
      });
      if (window.currentServerId) {
        server.value = window.currentServerId;
      }
    }
  }

  function initProgressiveRows() {
    var tbody = document.getElementById('clientsIndexTbody')
      || document.querySelector('#clientsTable tbody');
    if (!tbody) return;

    var isMobile = window.matchMedia('(max-width: 1199.98px)').matches;
    var batch = isMobile ? 30 : 50;
    var rows = Array.prototype.slice.call(tbody.querySelectorAll('tr.client-row'));
    var shown = 0;
    var progressiveSentinel = null;
    var loadBtn = null;
    var loadingMore = false;
    var loadMoreUrl = tbody.getAttribute('data-load-more-url') || '';
    var take = Number(tbody.getAttribute('data-take') || 150) || 150;
    var ensureAllPromise = null;

    function readTotalCount() {
      var n = Number(tbody.getAttribute('data-total-count') || 0);
      return Number.isFinite(n) && n > 0 ? n : 0;
    }

    /** لا تعتمد على الترويسة وحدها — بعض الـ proxies تحذف X-Clients-* */
    function computeHasMore() {
      var total = readTotalCount();
      if (total > 0) return rows.length < total;
      return tbody.getAttribute('data-has-more') === '1';
    }

    var serverHasMore = computeHasMore();
    tbody.setAttribute('data-has-more', serverHasMore ? '1' : '0');

    function refreshRowList() {
      rows = Array.prototype.slice.call(tbody.querySelectorAll('tr.client-row'));
      serverHasMore = computeHasMore();
      tbody.setAttribute('data-has-more', serverHasMore ? '1' : '0');
      tbody.setAttribute('data-loaded-count', String(rows.length));
    }

    function updateLoadProgressUi() {
      var total = readTotalCount();
      var chip = document.getElementById('clientsVisibleCountOpsChip');
      var label = chip && chip.querySelector('.clients-ops-count-chip__label');
      if (label) {
        if (serverHasMore && total > 0) {
          label.textContent = 'محمّل ' + rows.length + '/' + total;
        } else {
          label.textContent = 'ظاهر';
        }
      }
      syncOpsCounts();
    }

    function remainingInDom() {
      return Math.max(0, rows.length - shown);
    }

    function cleanupSentinelIfDone() {
      if (remainingInDom() > 0 || serverHasMore) return;
      if (progressiveSentinel && progressiveSentinel.parentNode) {
        progressiveSentinel.remove();
        progressiveSentinel = null;
      }
      loadBtn = null;
    }

    function revealMoreLocal() {
      var end = Math.min(shown + batch, rows.length);
      for (var i = shown; i < end; i++) {
        rows[i].classList.remove('clients-ops-row-deferred');
      }
      shown = end;
      cleanupSentinelIfDone();
      updateLoadProgressUi();
    }

    async function fetchMoreFromServer() {
      refreshRowList();
      if (!serverHasMore || !loadMoreUrl || loadingMore) return false;
      loadingMore = true;
      try {
        var skip = rows.length;
        var url = loadMoreUrl
          + (loadMoreUrl.indexOf('?') >= 0 ? '&' : '?')
          + 'skip=' + encodeURIComponent(String(skip))
          + '&take=' + encodeURIComponent(String(take));
        var res = await fetch(url, {
          headers: { 'Accept': 'text/html', 'X-Requested-With': 'XMLHttpRequest' },
          credentials: 'same-origin'
        });
        if (!res.ok) throw new Error('load-more failed');
        var html = await res.text();
        var totalHeader = res.headers.get('X-Clients-Total');
        if (totalHeader) tbody.setAttribute('data-total-count', totalHeader);
        var hasMoreHeader = res.headers.get('X-Clients-Has-More');
        if (hasMoreHeader === '0' || hasMoreHeader === '1') {
          tbody.setAttribute('data-has-more', hasMoreHeader);
        }
        if (html && html.trim()) {
          var wrap = document.createElement('tbody');
          wrap.innerHTML = html;
          var metaRow = wrap.querySelector('tr[data-clients-window-meta]');
          if (metaRow) {
            var metaTotal = metaRow.getAttribute('data-total');
            var metaHasMore = metaRow.getAttribute('data-has-more');
            if (metaTotal) tbody.setAttribute('data-total-count', metaTotal);
            if (metaHasMore === '0' || metaHasMore === '1') {
              tbody.setAttribute('data-has-more', metaHasMore);
            }
            metaRow.remove();
          }
          var newRows = Array.prototype.slice.call(wrap.querySelectorAll('tr.client-row'));
          if (newRows.length === 0) {
            tbody.setAttribute('data-has-more', '0');
            refreshRowList();
            return true;
          }
          newRows.forEach(function (row) {
            // لا نؤجّل الصفوف الجديدة — الفلتر يتحكم بالإظهار/الإخفاء مباشرة
            if (progressiveSentinel) tbody.insertBefore(row, progressiveSentinel);
            else tbody.appendChild(row);
            var activeFilter = window.currentFilter || 'all';
            if (activeFilter && activeFilter !== 'all') {
              var show = rowMatchesOpsStatus(row, activeFilter)
                && rowMatchesOpsServer(row, window.currentServerId || '')
                && rowMatchesOpsSearch(row);
              setOpsRowVisible(row, show);
            }
          });
          refreshRowList();
          if (typeof window.applyColumnVisibility === 'function') {
            window.applyColumnVisibility();
          }
        } else {
          tbody.setAttribute('data-has-more', '0');
          refreshRowList();
        }
        updateLoadProgressUi();
        return true;
      } catch (err) {
        return false;
      } finally {
        loadingMore = false;
        cleanupSentinelIfDone();
      }
    }

    async function revealMore() {
      if (remainingInDom() > 0) {
        revealMoreLocal();
        return;
      }
      if (serverHasMore) {
        var ok = await fetchMoreFromServer();
        if (ok) revealMoreLocal();
      }
    }

    function revealAllLoaded() {
      refreshRowList();
      for (var i = 0; i < rows.length; i++) {
        rows[i].classList.remove('clients-ops-row-deferred');
      }
      shown = rows.length;
      cleanupSentinelIfDone();
      updateLoadProgressUi();
    }

    /**
     * يجلب كل الدفعات من الخادم ثم يظهرها — حتى لا يختفي مشترك خارج أول نافذة.
     */
    function ensureAllRowsLoaded() {
      if (ensureAllPromise) return ensureAllPromise;
      refreshRowList();
      if (!computeHasMore()) {
        revealAllLoaded();
        return Promise.resolve();
      }
      tbody.setAttribute('data-clients-loading-all', '1');
      var previousTake = take;
      take = Math.max(take, 1000);
      ensureAllPromise = (async function () {
        try {
          var guard = 0;
          var stagnant = 0;
          var lastCount = rows.length;
          while (computeHasMore() && guard < 80) {
            guard += 1;
            var ok = await fetchMoreFromServer();
            refreshRowList();
            if (!ok) break;
            if (rows.length <= lastCount) {
              stagnant += 1;
              if (stagnant >= 2) {
                tbody.setAttribute('data-has-more', '0');
                serverHasMore = false;
                break;
              }
            } else {
              stagnant = 0;
              lastCount = rows.length;
            }
          }
          revealAllLoaded();
        } finally {
          take = previousTake;
          tbody.removeAttribute('data-clients-loading-all');
          ensureAllPromise = null;
          updateLoadProgressUi();
        }
      })();
      return ensureAllPromise;
    }

    var statusFromUrl = '';
    var receiverFromUrl = '';
    var serverFromUrl = '';
    try {
      var params = new URLSearchParams(window.location.search);
      statusFromUrl = (params.get('status') || '').trim();
      receiverFromUrl = (params.get('receiverId') || '').trim();
      serverFromUrl = (params.get('serverId') || '').trim();
    } catch (err) { /* ignore */ }
    var needsFullListUpfront = !!(statusFromUrl && statusFromUrl.toLowerCase() !== 'all')
      || !!receiverFromUrl
      || !!serverFromUrl;

    // دفعة أولى أصغر لتسريع أول رسم — ثم نجلب الباقي تلقائياً في الخلفية
    if (needsFullListUpfront) {
      ensureAllRowsLoaded().then(function () {
        if (typeof window.filterByStatus === 'function') {
          var mapped = statusFromUrl.toLowerCase() === 'newthismonth' ? 'newThisMonth'
            : statusFromUrl.toLowerCase() === 'offlineunknown' ? 'offlineUnknown'
            : statusFromUrl.toLowerCase() === 'offlinen' ? 'offlineN'
            : statusFromUrl.toLowerCase() === 'overdueinstallation' ? 'overdueInstallation'
            : (statusFromUrl || window.currentFilter || 'all');
          window.filterByStatus(mapped);
        }
      });
    } else if (rows.length > batch || serverHasMore) {
      // أظهر كل الصفوف المحمّلة فوراً — الفلتر يعتمد على clients-ops-filter-hide فقط
      shown = rows.length;
      rows.forEach(function (row) { row.classList.remove('clients-ops-row-deferred'); });

      progressiveSentinel = document.createElement('tr');
      progressiveSentinel.className = 'clients-ops-progressive-sentinel';
      progressiveSentinel.setAttribute('aria-hidden', 'true');
      progressiveSentinel.innerHTML =
        '<td colspan="24" class="clients-ops-progressive-sentinel__cell"></td>';
      tbody.appendChild(progressiveSentinel);

      if ('IntersectionObserver' in window && progressiveSentinel) {
        var io = new IntersectionObserver(function (entries) {
          entries.forEach(function (entry) {
            if (entry.isIntersecting) revealMore();
          });
        }, { rootMargin: '280px 0px' });
        io.observe(progressiveSentinel);
      }

      var schedule = window.requestIdleCallback || function (cb) { return setTimeout(cb, 50); };
      schedule(function () {
        ensureAllRowsLoaded().then(function () {
          if (typeof window.__clientsOpsReapplyFilter === 'function') {
            window.__clientsOpsReapplyFilter();
          }
        });
      });
    } else {
      shown = rows.length;
    }

    updateLoadProgressUi();

    window.clientsOpsRevealAllRows = revealAllLoaded;
    window.clientsOpsEnsureAllRowsLoaded = ensureAllRowsLoaded;
    window.__clientsOpsReapplyFilter = function () {
      applyOpsStatusFilter(window.currentFilter || 'all');
    };
  }

  function initDrawer() {
    var drawer = document.getElementById('clientsOpsDrawer');
    if (!drawer) return;
    ensureDrawerOnBody(drawer);
    drawer.querySelectorAll('[data-drawer-close]').forEach(function (el) {
      el.addEventListener('click', closeDrawer);
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape') closeDrawer();
    });

    drawer.addEventListener('click', function (e) {
      var target = e.target;
      if (!(target instanceof Element)) return;
      var field = target.closest('[data-copy-field]');
      if (!field || !drawer.contains(field)) return;
      e.preventDefault();
      e.stopPropagation();
      var text = field.dataset.copyValue || '';
      if (!text) {
        showCopyToast('لا توجد قيمة للنسخ');
        return;
      }
      copyText(text).then(function () {
        field.classList.add('is-copied');
        setTimeout(function () { field.classList.remove('is-copied'); }, 700);
        showCopyToast('تم النسخ: ' + (text.length > 42 ? text.slice(0, 42) + '…' : text));
      }).catch(function () {
        showCopyToast('تعذر النسخ');
      });
    });

    var table = document.getElementById('clientsTable');
    if (!table) return;

    table.addEventListener('click', function (e) {
      var target = e.target;
      if (!(target instanceof Element)) return;

      var openBtn = target.closest('[data-ops-open-drawer]');
      if (openBtn) {
        var openRow = openBtn.closest('tr.client-row');
        if (!openRow) return;
        e.preventDefault();
        e.stopPropagation();
        openDrawer(openRow);
        return;
      }

      if (target.closest('a, button, input, select, textarea, label, form, .dropdown-menu, .clients-select-cell, .clients-actions-cell')) {
        return;
      }
      var row = target.closest('tr.client-row');
      if (!row) return;
      e.preventDefault();
      e.stopPropagation();
      openDrawer(row);
    }, true);
  }

  /**
   * مسار فلترة جذري: يملك النقر + window.filterByStatus بالكامل.
   * لا يعتمد على أغلفة Index التي كانت تتعارض مع التحميل النافذي.
   */
  function installOpsFilter() {
    window.__clientsFilterCore = applyOpsStatusFilter;
    window.filterByStatus = runOpsFilter;
    window.filterByStatus.__clientsOpsFilter = true;

    if (window.__clientsOpsFilterClickBound) return;
    window.__clientsOpsFilterClickBound = true;

    document.addEventListener('click', function (e) {
      if (!pageRoot()) return;
      var target = e.target;
      if (!(target instanceof Element)) return;

      var customBtn = target.closest('#clientsOfflineCustomBtn');
      if (customBtn) {
        e.preventDefault();
        e.stopPropagation();
        var input = document.getElementById('clientsOfflineCustomDays');
        var days = input ? parseInt(input.value, 10) : 5;
        if (!isFinite(days) || days < 1) days = 1;
        if (days > 365) days = 365;
        window.currentOfflineDaysMin = days;
        if (input) input.value = String(days);
        var label = document.getElementById('statOfflineNLabel');
        if (label) label.textContent = String(days);
        runOpsFilter('offlineN');
        return;
      }

      var btn = target.closest('.clients-ops-seg.is-filter, .stat-item.is-filter, .filter-btn[data-filter]');
      if (!btn) return;
      var filterType = btn.getAttribute('data-filter');
      if (!filterType) return;
      e.preventDefault();
      e.stopPropagation();
      runOpsFilter(filterType);
    }, true);
  }

  function disableHeavyDataTables() {
    window.__clientsOpsSkipDataTables = true;
    if (typeof window.initClientsTableIfDesktop === 'function') {
      var original = window.initClientsTableIfDesktop;
      window.initClientsTableIfDesktop = function () {
        if (pageRoot()) {
          document.body.classList.toggle(
            'clients-cards-mode',
            window.matchMedia('(max-width: 1199.98px)').matches
          );
          if (typeof $.fn.DataTable !== 'undefined' && $.fn.DataTable.isDataTable('#clientsTable')) {
            try {
              $('#clientsTable').DataTable().destroy();
              $('#clientsTable').removeAttr('style');
            } catch (err) { /* ignore */ }
          }
          runOpsFilter(window.currentFilter || 'all');
          return;
        }
        return original.apply(this, arguments);
      };
    }
  }

  function isClientsOpsModal(modal) {
    if (!modal || !modal.classList || !modal.classList.contains('modal')) return false;
    if (modal.classList.contains('clients-ops-sheet')) return true;
    if (modal.classList.contains('temp-speed-modal') || modal.classList.contains('recurring-speed-modal')) return true;
    if (modal.classList.contains('bulk-delete-modal')) return true;
    var id = modal.id || '';
    return /^(bulkExpirationModal|clientInfoImportModal|bulkSyncMikroTikModal|bulkVipModal|bulkTopUpModal|copyToTowerModal|temporarySpeedModal|recurringSpeedModal|bulkChangeProfileModal|actionServersModal|bulkDeleteSelectedModal)$/.test(id);
  }

  function hostClientsOpsModal(modal) {
    if (!modal) return;
    modal.classList.add('clients-ops-sheet');
    if (modal.parentElement !== document.body) {
      document.body.appendChild(modal);
    }
  }

  function elevateClientsOpsBackdrops() {
    document.querySelectorAll('.modal-backdrop').forEach(function (backdrop) {
      backdrop.classList.add('clients-ops-sheet-backdrop');
      backdrop.style.zIndex = '4290';
    });
  }

  function initClientsOpsModals() {
    var ids = [
      'bulkExpirationModal',
      'clientInfoImportModal',
      'bulkSyncMikroTikModal',
      'bulkVipModal',
      'bulkTopUpModal',
      'copyToTowerModal',
      'temporarySpeedModal',
      'recurringSpeedModal',
      'bulkChangeProfileModal',
      'actionServersModal',
      'bulkDeleteSelectedModal'
    ];
    ids.forEach(function (id) {
      hostClientsOpsModal(document.getElementById(id));
    });

    document.addEventListener('show.bs.modal', function (e) {
      var modal = e.target;
      if (!isClientsOpsModal(modal)) return;
      closeDrawer();
      hostClientsOpsModal(modal);
      document.body.classList.add('clients-ops-sheet-open');
    }, true);

    document.addEventListener('shown.bs.modal', function (e) {
      var modal = e.target;
      if (!isClientsOpsModal(modal)) return;
      elevateClientsOpsBackdrops();
      modal.style.zIndex = '4300';
      modal.style.pointerEvents = 'auto';
      if (window.jQuery && typeof window.jQuery.fn.select2 === 'function') {
        window.jQuery(modal).find('select').each(function () {
          var $el = window.jQuery(this);
          if ($el.hasClass('no-select2')) return;
          if ($el.data('select2')) {
            try {
              $el.select2('destroy');
            } catch (err) { /* ignore */ }
          }
          $el.select2({
            width: '100%',
            dropdownParent: window.jQuery(modal),
            dir: document.documentElement.getAttribute('dir') || 'rtl'
          });
        });
      }
    });

    document.addEventListener('hidden.bs.modal', function (e) {
      if (!isClientsOpsModal(e.target)) return;
      if (!document.querySelector('.clients-ops-sheet.show, .modal.clients-ops-sheet.show')) {
        document.body.classList.remove('clients-ops-sheet-open');
      }
    });
  }

  function placeToolbarPanel(toggle, menu) {
    if (!toggle || !menu) return;
    var rect = toggle.getBoundingClientRect();
    var width = Math.min(320, Math.max(280, window.innerWidth - 16));
    var rtl = document.documentElement.dir === 'rtl'
      || getComputedStyle(document.documentElement).direction === 'rtl';
    var left = rtl ? (rect.right - width) : rect.left;
    left = Math.max(8, Math.min(left, window.innerWidth - width - 8));
    var top = rect.bottom + 8;
    menu.style.setProperty('position', 'fixed', 'important');
    menu.style.setProperty('width', width + 'px', 'important');
    menu.style.setProperty('max-width', width + 'px', 'important');
    menu.style.setProperty('left', left + 'px', 'important');
    menu.style.setProperty('right', 'auto', 'important');
    menu.style.setProperty('top', top + 'px', 'important');
    menu.style.setProperty('bottom', 'auto', 'important');
    menu.style.setProperty('transform', 'none', 'important');
    menu.style.setProperty('z-index', '5000', 'important');
    menu.setAttribute('data-placed', '1');
    window.requestAnimationFrame(function () {
      if (menu.getAttribute('data-placed') !== '1') return;
      var mr = menu.getBoundingClientRect();
      if (mr.bottom > window.innerHeight - 8) {
        var flipped = Math.max(8, rect.top - mr.height - 8);
        menu.style.setProperty('top', flipped + 'px', 'important');
      }
      if (mr.right > window.innerWidth - 8) {
        menu.style.setProperty('left', Math.max(8, window.innerWidth - mr.width - 8) + 'px', 'important');
      }
    });
  }

  function closeToolbarPanels() {
    ['clientsOpsFieldsToggle', 'clientsOpsMoreToggle'].forEach(function (toggleId) {
      var toggle = document.getElementById(toggleId);
      var menuId = toggle && toggle.getAttribute('aria-controls');
      var menu = menuId ? document.getElementById(menuId) : null;
      if (!toggle || !menu) return;
      menu.classList.remove('show');
      menu.removeAttribute('data-placed');
      menu.hidden = true;
      menu.style.removeProperty('top');
      menu.style.removeProperty('left');
      toggle.classList.remove('show');
      toggle.setAttribute('aria-expanded', 'false');
    });
    var toolbar = document.getElementById('clientsOpsToolbar');
    if (toolbar) toolbar.classList.remove('is-menu-open');
  }

  function initToolbarDropdowns() {
    var pairs = [
      { toggleId: 'clientsOpsFieldsToggle', menuId: 'clientsOpsFieldsMenu' },
      { toggleId: 'clientsOpsMoreToggle', menuId: 'clientsOpsMoreMenu' }
    ];

    function closeMenu(toggle, menu) {
      if (!toggle || !menu) return;
      menu.classList.remove('show');
      menu.removeAttribute('data-placed');
      menu.hidden = true;
      toggle.classList.remove('show');
      toggle.setAttribute('aria-expanded', 'false');
      var toolbar = document.getElementById('clientsOpsToolbar');
      if (toolbar) toolbar.classList.remove('is-menu-open');
    }

    function openMenu(toggle, menu) {
      if (!toggle || !menu) return;
      pairs.forEach(function (p) {
        if (p.toggleId === toggle.id) return;
        closeMenu(document.getElementById(p.toggleId), document.getElementById(p.menuId));
      });
      menu.hidden = false;
      menu.classList.add('show');
      toggle.classList.add('show');
      toggle.setAttribute('aria-expanded', 'true');
      var toolbar = document.getElementById('clientsOpsToolbar');
      if (toolbar) toolbar.classList.add('is-menu-open');
      placeToolbarPanel(toggle, menu);
    }

    closeToolbarPanels();

    pairs.forEach(function (pair) {
      var toggle = document.getElementById(pair.toggleId);
      var menu = document.getElementById(pair.menuId);
      if (!toggle || !menu || toggle.dataset.opsPanelBound) return;
      toggle.dataset.opsPanelBound = '1';
      toggle.removeAttribute('data-bs-toggle');
      toggle.addEventListener('click', function (e) {
        e.preventDefault();
        e.stopPropagation();
        if (menu.classList.contains('show') && menu.getAttribute('data-placed') === '1') {
          closeMenu(toggle, menu);
        } else {
          openMenu(toggle, menu);
        }
      });
    });

    document.addEventListener('click', function (e) {
      var t = e.target;
      if (!t || !t.closest) return;
      pairs.forEach(function (pair) {
        var toggle = document.getElementById(pair.toggleId);
        var menu = document.getElementById(pair.menuId);
        if (!toggle || !menu || !menu.classList.contains('show')) return;
        if (toggle.contains(t) || menu.contains(t)) return;
        closeMenu(toggle, menu);
      });
    });

    document.addEventListener('keydown', function (e) {
      if (e.key !== 'Escape') return;
      closeToolbarPanels();
    });

    window.addEventListener('resize', function () {
      pairs.forEach(function (pair) {
        var toggle = document.getElementById(pair.toggleId);
        var menu = document.getElementById(pair.menuId);
        if (toggle && menu && menu.getAttribute('data-placed') === '1') {
          placeToolbarPanel(toggle, menu);
        }
      });
    }, { passive: true });

    window.clientsOpsCloseToolbarPanels = closeToolbarPanels;
    window.clientsOpsPlaceToolbarPanel = placeToolbarPanel;
  }

  function syncDeviceClass() {
    var width = window.innerWidth || document.documentElement.clientWidth || 1200;
    var body = document.body;
    body.classList.remove('clients-device-mobile', 'clients-device-tablet', 'clients-device-laptop');
    if (width < 768) {
      body.classList.add('clients-device-mobile');
    } else if (width < 1200) {
      body.classList.add('clients-device-tablet');
    } else {
      body.classList.add('clients-device-laptop');
    }
    body.classList.toggle('clients-cards-mode', width < 1200);
    var root = pageRoot();
    if (root) {
      root.setAttribute('data-clients-device', width < 768 ? 'mobile' : (width < 1200 ? 'tablet' : 'laptop'));
    }
  }

  var PAGE_SIZE_KEY = 'clients.ops.pageSize.v1';
  var pagingState = { page: 1, pageSize: 40, loading: false };

  function readSavedPageSize() {
    try {
      var raw = localStorage.getItem(PAGE_SIZE_KEY);
      if (raw === 'all' || raw === '0') return 0;
      var n = parseInt(raw, 10);
      if (n === 20 || n === 40 || n === 100) return n;
    } catch (err) { /* ignore */ }
    return 40;
  }

  function persistPageSize(size) {
    try {
      localStorage.setItem(PAGE_SIZE_KEY, size <= 0 ? 'all' : String(size));
    } catch (err) { /* ignore */ }
  }

  function currentPageSize() {
    return pagingState.pageSize;
  }

  function buildListQuery(extra) {
    var params = new URLSearchParams();
    var status = window.currentFilter || 'all';
    if (status && status !== 'all') params.set('status', status);
    var q = String(window.clientsCardSearchQuery || '').trim();
    if (q) params.set('q', q);
    if (window.currentServerId) params.set('serverId', window.currentServerId);
    if (window.currentReceiverId) params.set('receiverId', window.currentReceiverId);
    if (status === 'offlineN') params.set('offlineDays', String(window.currentOfflineDaysMin || 5));
    params.set('page', String((extra && extra.page) || pagingState.page || 1));
    params.set('pageSize', currentPageSize() <= 0 ? 'all' : String(currentPageSize()));
    params.set('sort', currentSort.col || 'createdDate');
    params.set('dir', currentSort.dir || 'desc');
    return params;
  }

  function updatePagerUi(matched, skip, count, page, pageSize) {
    var tbody = document.getElementById('clientsIndexTbody');
    if (tbody) {
      tbody.setAttribute('data-matched-count', String(matched));
      tbody.setAttribute('data-skip', String(skip));
      tbody.setAttribute('data-loaded-count', String(count));
      tbody.setAttribute('data-page', String(page));
      tbody.setAttribute('data-page-size', String(pageSize));
    }
    var from = matched === 0 ? 0 : skip + 1;
    var to = skip + count;
    var status = document.getElementById('clientsOpsPagerStatus');
    if (status) status.textContent = from + '–' + to + ' من ' + matched;
    var pageCount = pageSize <= 0 ? 1 : Math.max(1, Math.ceil(matched / Math.max(1, pageSize)));
    var prev = document.getElementById('clientsOpsPagePrev');
    var next = document.getElementById('clientsOpsPageNext');
    if (prev) prev.disabled = page <= 1;
    if (next) next.disabled = page >= pageCount;
    var visible = document.getElementById('clientsVisibleCountOps');
    if (visible) visible.textContent = String(matched);
    var empty = document.querySelector('.clients-ops-empty');
    if (empty) empty.hidden = count > 0;
    else if (count === 0) {
      var host = document.querySelector('.clients-table-scroll');
      if (host && !host.querySelector('.clients-ops-empty')) {
        var el = document.createElement('div');
        el.className = 'clients-ops-empty';
        el.setAttribute('role', 'status');
        el.textContent = 'لا يوجد مشتركون للعرض.';
        host.appendChild(el);
      }
    }
  }

  function restoreRowSelection() {
    var set = window.clientsSelectedIds;
    document.querySelectorAll('.client-select-check').forEach(function (chk) {
      chk.checked = !!(set && set.has(String(chk.value)));
    });
  }

  async function fetchMatchingRows() {
    var tbody = document.getElementById('clientsIndexTbody');
    var urlBase = tbody && tbody.getAttribute('data-matching-url');
    if (!urlBase) return [];
    var url = urlBase + (urlBase.indexOf('?') >= 0 ? '&' : '?') + buildListQuery({ page: 1 }).toString();
    var res = await fetch(url, {
      headers: { 'Accept': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
      credentials: 'same-origin'
    });
    if (!res.ok) throw new Error('matching failed');
    var data = await res.json();
    window.clientsMatchingRows = (data && data.items) || [];
    return window.clientsMatchingRows;
  }

  async function reloadClientsPage(opts) {
    var tbody = document.getElementById('clientsIndexTbody')
      || document.querySelector('#clientsTable tbody');
    if (!tbody) return;
    if (pagingState.loading) {
      pagingState.reloadQueued = opts || {};
      return;
    }
    if (opts && opts.resetPage) pagingState.page = 1;
    if (opts && opts.page) pagingState.page = opts.page;
    pagingState.loading = true;
    tbody.setAttribute('data-clients-loading-all', '1');
    if (typeof closeToolbarPanels === 'function') closeToolbarPanels();
    try {
      var urlBase = tbody.getAttribute('data-load-more-url') || '';
      var url = urlBase + (urlBase.indexOf('?') >= 0 ? '&' : '?') + buildListQuery().toString();
      var res = await fetch(url, {
        headers: { 'Accept': 'text/html', 'X-Requested-With': 'XMLHttpRequest' },
        credentials: 'same-origin'
      });
      if (!res.ok) throw new Error('page load failed');
      var html = await res.text();
      if (!html || html.indexOf('data-clients-window-meta') < 0) {
        throw new Error('page payload rejected');
      }
      var wrap = document.createElement('tbody');
      wrap.innerHTML = html;
      var meta = wrap.querySelector('tr[data-clients-window-meta]');
      var matched = Number((meta && meta.getAttribute('data-matched')) || res.headers.get('X-Clients-Matched') || 0);
      var skip = Number((meta && meta.getAttribute('data-skip')) || res.headers.get('X-Clients-Skip') || 0);
      var page = Number((meta && meta.getAttribute('data-page')) || pagingState.page || 1);
      var pageSize = currentPageSize();
      var nextRows = wrap.querySelectorAll('tr.client-row');
      if (!meta || (nextRows.length === 0 && matched > 0)) {
        throw new Error('page rows missing');
      }
      if (meta) meta.remove();
      tbody.innerHTML = '';
      Array.prototype.slice.call(wrap.querySelectorAll('tr.client-row')).forEach(function (row) {
        tbody.appendChild(row);
      });
      pagingState.page = page;
      updatePagerUi(matched, skip, tbody.querySelectorAll('tr.client-row').length, page, pageSize);
      restoreRowSelection();
      if (typeof window.applyColumnVisibility === 'function') {
        window.applyColumnVisibility();
      }
      if (typeof window.loadConnectionStatus === 'function') {
        window.loadConnectionStatus(false);
      }
      fetchMatchingRows().catch(function () { /* ignore */ });
      syncOpsCounts();
    } catch (err) {
      /* أبقِ الصفحة الحالية إن فشل الجلب */
    } finally {
      pagingState.loading = false;
      tbody.removeAttribute('data-clients-loading-all');
      if (pagingState.reloadQueued) {
        var queued = pagingState.reloadQueued;
        pagingState.reloadQueued = null;
        reloadClientsPage(queued);
      }
    }
  }

  function initServerPaging() {
    var tbody = document.getElementById('clientsIndexTbody')
      || document.querySelector('#clientsTable tbody');
    if (!tbody) return;

    var urlPageSize = '';
    try { urlPageSize = (new URLSearchParams(window.location.search).get('pageSize') || '').trim(); } catch (e) { /* ignore */ }
    pagingState.pageSize = urlPageSize
      ? (urlPageSize === 'all' ? 0 : (parseInt(urlPageSize, 10) || 40))
      : readSavedPageSize();
    if (pagingState.pageSize !== 0 && pagingState.pageSize !== 20 && pagingState.pageSize !== 40 && pagingState.pageSize !== 100) {
      pagingState.pageSize = 40;
    }
    pagingState.page = Number(tbody.getAttribute('data-page') || 1) || 1;

    var sizeSel = document.getElementById('clientsOpsPageSize');
    if (sizeSel) {
      sizeSel.value = pagingState.pageSize <= 0 ? 'all' : String(pagingState.pageSize);
      sizeSel.addEventListener('change', function () {
        pagingState.pageSize = sizeSel.value === 'all' ? 0 : (parseInt(sizeSel.value, 10) || 40);
        persistPageSize(pagingState.pageSize);
        reloadClientsPage({ resetPage: true });
      });
    }

    var prev = document.getElementById('clientsOpsPagePrev');
    var next = document.getElementById('clientsOpsPageNext');
    if (prev) prev.addEventListener('click', function () {
      if (pagingState.page > 1) reloadClientsPage({ page: pagingState.page - 1 });
    });
    if (next) next.addEventListener('click', function () {
      reloadClientsPage({ page: pagingState.page + 1 });
    });

    window.clientsSelectedIds = window.clientsSelectedIds || new Set();
    window.clientsSelectedMeta = window.clientsSelectedMeta || new Map();
    window.clientsOpsReloadPage = reloadClientsPage;
    window.clientsOpsEnsureAllRowsLoaded = function () {
      return fetchMatchingRows().then(function () { return undefined; });
    };

    document.addEventListener('change', function (e) {
      if (!(e.target && e.target.classList && e.target.classList.contains('client-select-check'))) return;
      var id = String(e.target.value || '');
      if (!id) return;
      if (e.target.checked) window.clientsSelectedIds.add(id);
      else window.clientsSelectedIds.delete(id);
    });

    ['clientsSelectAll', 'clientsSelectAllMobile'].forEach(function (id) {
      var box = document.getElementById(id);
      if (!box) return;
      box.addEventListener('change', function () {
        var checked = box.checked;
        fetchMatchingRows().then(function (items) {
          window.clientsSelectedIds = new Set();
          window.clientsSelectedMeta = new Map();
          if (checked) {
            items.forEach(function (item) {
              window.clientsSelectedIds.add(String(item.id));
              window.clientsSelectedMeta.set(String(item.id), item);
            });
          }
          restoreRowSelection();
          syncOpsCounts();
          if (typeof window.updateBulkSelectedHint === 'function') window.updateBulkSelectedHint();
        }).catch(function () {
          document.querySelectorAll('.client-select-check').forEach(function (chk) {
            chk.checked = checked;
            if (checked) window.clientsSelectedIds.add(String(chk.value));
            else window.clientsSelectedIds.delete(String(chk.value));
          });
        });
      }, true);
    });

    var ssrSize = Number(tbody.getAttribute('data-page-size') || 40);
    var ssrQuery = '';
    try { ssrQuery = (new URLSearchParams(window.location.search).get('q') || '').trim(); } catch (e2) { /* ignore */ }
    if (ssrQuery) {
      window.clientsCardSearchQuery = ssrQuery;
      var search = document.getElementById('clientsOpsSearchInput');
      if (search) search.value = ssrQuery;
    }
    // SSR already applied URL filters; only reload if saved page size differs from first paint.
    if (!urlPageSize && pagingState.pageSize !== (ssrSize <= 0 ? 0 : ssrSize) && !(ssrSize === 40 && pagingState.pageSize === 40)) {
      persistPageSize(pagingState.pageSize);
      reloadClientsPage({ resetPage: true });
    } else {
      fetchMatchingRows().catch(function () { /* ignore */ });
      updatePagerUi(
        Number(tbody.getAttribute('data-matched-count') || 0),
        Number(tbody.getAttribute('data-skip') || 0),
        tbody.querySelectorAll('tr.client-row').length,
        pagingState.page,
        pagingState.pageSize
      );
    }
  }

  function boot() {
    if (!pageRoot()) return;
    // أوقف DataTables مبكراً قبل أي تهيئة ثقيلة
    window.__clientsOpsSkipDataTables = true;
    syncDeviceClass();
    disableHeavyDataTables();
    initServerPaging();
    initToolbar();
    initToolbarDropdowns();
    initSort();
    initDrawer();
    initClientsOpsModals();
    installOpsFilter();
    var initialFilter = window.currentFilter || 'all';
    if (initialFilter && initialFilter !== 'all') {
      runOpsFilter(initialFilter);
    } else {
      syncSegments(initialFilter);
      syncOpsCounts();
    }
    document.addEventListener('change', function (e) {
      if (e.target && e.target.classList && e.target.classList.contains('client-select-check')) {
        syncOpsCounts();
      }
    });
    var resizeTimer = null;
    window.addEventListener('resize', function () {
      clearTimeout(resizeTimer);
      resizeTimer = setTimeout(syncDeviceClass, 120);
    });
  }

  // إشارة فورية قبل DOMContentLoaded حتى تتخطى السكربتات الأخرى DataTables
  if (document.querySelector('.radtk-page-clients-index.clients-ops-mode')) {
    window.__clientsOpsSkipDataTables = true;
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', boot);
  } else {
    boot();
  }

  window.clientsOpsList = {
    openDrawer: openDrawer,
    closeDrawer: closeDrawer,
    syncOpsCounts: syncOpsCounts,
    syncBulkSortUi: syncBulkSortUi,
    applySort: applySort,
    getSort: function () { return { col: currentSort.col, dir: currentSort.dir }; }
  };
})();
