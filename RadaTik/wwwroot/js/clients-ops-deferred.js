/**
 * Deferred Clients ops helpers — loads after first paint (defer).
 * Keeps heavy secondary work off the critical path of clients-ops-list.js.
 */
(function () {
  'use strict';

  function whenIdle(fn, timeout) {
    if (typeof requestIdleCallback === 'function') {
      requestIdleCallback(function () { fn(); }, { timeout: timeout || 2500 });
    } else {
      setTimeout(fn, 0);
    }
  }

  function warmPresenceForVisibleSelection() {
    if (typeof window.clientsEnsurePresenceServers !== 'function') return;
    var rows = Array.prototype.slice.call(
      document.querySelectorAll('.client-select-check:checked')
    ).map(function (chk) {
      return chk.closest('tr.client-row');
    }).filter(Boolean);
    if (!rows.length) return;
    window.clientsEnsurePresenceServers(rows);
  }

  document.addEventListener('change', function (e) {
    var t = e.target;
    if (!t || !t.classList || !t.classList.contains('client-select-check')) return;
    whenIdle(warmPresenceForVisibleSelection, 1200);
  });

  whenIdle(function () {
    document.documentElement.setAttribute('data-clients-ops-deferred', '1');
  }, 2000);
})();
