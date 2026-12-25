/**
 * ClientPortal Area JS
 * Place ClientPortal-only behaviors here.
 */
(function () {
    'use strict';

    function updateBadge(elementId, count) {
        var badge = document.getElementById(elementId);
        if (!badge) {
            return;
        }

        if (!count || count <= 0) {
            badge.style.display = 'none';
            badge.textContent = '0';
            return;
        }

        badge.textContent = count > 99 ? '99+' : String(count);
        badge.style.display = 'inline-flex';
    }

    async function loadUnreadNotificationsCount() {
        try {
            var response = await fetch('/clientPortal/UnreadNotificationsCount', {
                method: 'GET',
                headers: { 'X-Requested-With': 'XMLHttpRequest' },
                credentials: 'same-origin'
            });

            if (!response.ok) {
                return;
            }

            var data = await response.json();
            updateBadge('clientPortalUnreadNotificationsBadge', Number(data && data.count ? data.count : 0));
            updateBadge('clientPortalOffersBadge', Number(data && data.offersUnconfirmed ? data.offersUnconfirmed : 0));
        } catch (error) {
            // Ignore transient errors and retry on next poll.
        }
    }

    if (document.getElementById('clientPortalUnreadNotificationsBadge')
        || document.getElementById('clientPortalOffersBadge')) {
        loadUnreadNotificationsCount();
        window.setInterval(loadUnreadNotificationsCount, 60000);
    }
})();

