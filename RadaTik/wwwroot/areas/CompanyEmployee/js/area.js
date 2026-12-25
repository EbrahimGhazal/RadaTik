/**
 * CompanyEmployee Area JS
 * Place CompanyEmployee-only behaviors here.
 */
(function () {
    'use strict';

    function updateBadge(badgeId, url) {
        var badge = document.getElementById(badgeId);
        if (!badge) return;

        fetch(url, {
            method: 'GET',
            headers: { 'X-Requested-With': 'XMLHttpRequest' },
            credentials: 'same-origin'
        })
            .then(function (response) {
                if (!response.ok) throw new Error('badge fetch failed');
                return response.json();
            })
            .then(function (data) {
                var count = Number(data && data.count ? data.count : 0);
                if (count > 0) {
                    badge.textContent = count > 99 ? '99+' : String(count);
                    badge.style.display = 'inline-flex';
                } else {
                    badge.style.display = 'none';
                }
                try {
                    window.dispatchEvent(new CustomEvent('radatik:nav-badges'));
                    if (window.RadatikShell && typeof window.RadatikShell.syncSidebarRailAlerts === 'function') {
                        window.RadatikShell.syncSidebarRailAlerts();
                    }
                } catch (_) { /* ignore */ }
            })
            .catch(function () {
                // keep sidebar stable on any transient request failure
            });
    }

    function updateUnreadNotificationsBadge() {
        updateBadge('employeeNotificationsUnreadBadge', '/employee/Notifications/UnreadCount');
    }

    function updateCsWaitingBadge() {
        updateBadge('csWaitingHumanBadge', '/employee/CustomerService/WaitingCount');
    }

    document.addEventListener('DOMContentLoaded', function () {
        updateUnreadNotificationsBadge();
        updateCsWaitingBadge();
        setInterval(updateUnreadNotificationsBadge, 30000);
        setInterval(updateCsWaitingBadge, 30000);
    });
})();
