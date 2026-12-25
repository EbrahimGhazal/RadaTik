/**
 * RadaTik — توقيت موحّد: Asia/Damascus لكل الأدوار والواجهات.
 * استخدم window.RadatikTime بدل toLocaleString/toLocaleTimeString الافتراضي للمتصفح.
 */
(function (global) {
  'use strict';

  var TZ = 'Asia/Damascus';
  var meta = typeof document !== 'undefined'
    ? document.querySelector('meta[name="radatik-timezone"]')
    : null;
  if (meta && meta.getAttribute('content')) {
    TZ = meta.getAttribute('content');
  }

  function toDate(value) {
    if (value == null || value === '') return null;
    if (value instanceof Date) {
      return Number.isNaN(value.getTime()) ? null : value;
    }
    if (typeof value === 'number') {
      var fromNumber = new Date(value);
      return Number.isNaN(fromNumber.getTime()) ? null : fromNumber;
    }
    var raw = String(value).trim();
    if (!raw) return null;
    // أرقام فقط بدون منطقة زمنية: اعتبرها بتوقيت دمشق إن جاء من السيرفر بدون Z
    var d = new Date(raw);
    return Number.isNaN(d.getTime()) ? null : d;
  }

  function format(value, options) {
    var d = toDate(value);
    if (!d) return '';
    var opts = Object.assign(
      {
        timeZone: TZ,
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
        hour: '2-digit',
        minute: '2-digit',
        hour12: false
      },
      options || {}
    );
    try {
      return new Intl.DateTimeFormat('en-GB', opts).format(d);
    } catch (e) {
      return d.toISOString();
    }
  }

  function formatDate(value) {
    return format(value, {
      hour: undefined,
      minute: undefined,
      second: undefined
    });
  }

  function formatTime(value, withSeconds) {
    return format(value, {
      year: undefined,
      month: undefined,
      day: undefined,
      second: withSeconds ? '2-digit' : undefined
    });
  }

  function formatDateTime(value, withSeconds) {
    return format(value, {
      second: withSeconds ? '2-digit' : undefined
    });
  }

  function now() {
    return new Date();
  }

  function nowLabel(withSeconds) {
    return formatDateTime(now(), !!withSeconds);
  }

  /**
   * املأ عناصر [data-radatik-clock] بساعة دمشق الحية.
   * data-radatik-clock="time" | "datetime" | "date"
   */
  function bindLiveClocks(root) {
    var scope = root || document;
    var nodes = scope.querySelectorAll('[data-radatik-clock]');
    if (!nodes.length) return;

    function tick() {
      nodes.forEach(function (el) {
        var mode = (el.getAttribute('data-radatik-clock') || 'time').toLowerCase();
        if (mode === 'date') el.textContent = formatDate(now());
        else if (mode === 'datetime') el.textContent = formatDateTime(now(), true);
        else el.textContent = formatTime(now(), true);
      });
    }

    tick();
    if (!global.__radatikClockTimer) {
      global.__radatikClockTimer = setInterval(tick, 1000);
    }
  }

  var api = {
    TZ: TZ,
    toDate: toDate,
    format: format,
    formatDate: formatDate,
    formatTime: formatTime,
    formatDateTime: formatDateTime,
    now: now,
    nowLabel: nowLabel,
    bindLiveClocks: bindLiveClocks
  };

  global.RadatikTime = api;

  if (typeof document !== 'undefined') {
    if (document.readyState === 'loading') {
      document.addEventListener('DOMContentLoaded', function () {
        bindLiveClocks(document);
      });
    } else {
      bindLiveClocks(document);
    }
  }
})(typeof window !== 'undefined' ? window : this);
