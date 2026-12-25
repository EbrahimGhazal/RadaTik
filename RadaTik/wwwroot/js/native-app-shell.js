/**
 * Capacitor shell: status bar above the app, pinned app bar, and background push alerts.
 */
(function () {
    'use strict';

    var capacitor = window.Capacitor;
    var plugins = capacitor && capacitor.Plugins ? capacitor.Plugins : null;
    var App = plugins ? plugins.App : null;
    var LocalNotifications = plugins ? plugins.LocalNotifications : null;
    var PushNotifications = plugins ? plugins.PushNotifications : null;
    var StatusBar = plugins ? plugins.StatusBar : null;
    var path = (window.location.pathname || '').toLowerCase();
    var countUrl = null;
    var openUrl = null;
    var lastCountKey = 'rt_native_unread_count';
    var registeredTokenKey = 'rt_native_push_token';
    var isNative = !!(capacitor && (typeof capacitor.isNativePlatform !== 'function' || capacitor.isNativePlatform()));
    var platform = capacitor && typeof capacitor.getPlatform === 'function' ? capacitor.getPlatform() : '';
    var brandColor = resolveBrandColor();

    if (path.indexOf('/clientportal') === 0) {
        countUrl = '/clientPortal/UnreadNotificationsCount';
        openUrl = '/clientPortal/Notifications';
    } else if (path.indexOf('/employee') === 0 || path.indexOf('/companyemployee') === 0) {
        countUrl = '/employee/notifications/UnreadCount';
        openUrl = '/employee/notifications';
    } else if (path.indexOf('/collectionpoint') === 0) {
        countUrl = '/collectionPoint/UnreadNotificationsCount';
        openUrl = '/collectionPoint/dashboard';
    } else if (path.indexOf('/networkmanager') === 0 || path.indexOf('/companyadmin') === 0) {
        countUrl = '/networkManager/notifications/UnreadCount';
        openUrl = '/networkManager/notifications';
    }

    function resolveBrandColor() {
        var ua = navigator.userAgent || '';
        if (/RadaTikNative\/company/i.test(ua) || path.indexOf('/networkmanager') === 0) {
            return '#6d28d9';
        }
        if (/RadaTikNative\/employee/i.test(ua) || path.indexOf('/employee') === 0) {
            return '#1d4ed8';
        }
        if (/RadaTikNative\/collection/i.test(ua) || path.indexOf('/collectionpoint') === 0) {
            return '#047857';
        }
        return '#0f766e';
    }

    function markNativeChrome() {
        if (!isNative) {
            return;
        }

        document.documentElement.classList.add('rt-native-app');
        if (platform === 'android' || /Android/i.test(navigator.userAgent || '')) {
            document.documentElement.classList.add('rt-native-android');
        }
    }

    async function showStatusBarAboveApp() {
        if (!StatusBar) {
            return;
        }

        try {
            if (StatusBar.setOverlaysWebView) {
                await StatusBar.setOverlaysWebView({ overlay: false });
            }
            if (StatusBar.show) {
                await StatusBar.show();
            }
            if (StatusBar.setStyle) {
                await StatusBar.setStyle({ style: 'DARK' });
            }
            if (StatusBar.setBackgroundColor) {
                await StatusBar.setBackgroundColor({ color: brandColor });
            }
        } catch (error) {
            // Older shells keep going with the native theme defaults.
        }
    }

    function pinAppBar() {
        if (!isNative) {
            return;
        }

        var header = document.querySelector('.main-content > .header.header-shell, .main-content > .header');
        if (!header) {
            return;
        }

        function shouldPin() {
            return window.matchMedia('(max-width: 1199.98px)').matches;
        }

        function sync() {
            if (!shouldPin()) {
                document.documentElement.classList.remove('rt-pin-app-bar');
                document.documentElement.style.removeProperty('--rt-app-bar-height');
                return;
            }

            document.documentElement.classList.add('rt-pin-app-bar');
            document.documentElement.style.setProperty('--rt-app-bar-height', header.offsetHeight + 'px');
        }

        sync();
        window.addEventListener('resize', sync);
        if (window.ResizeObserver) {
            new ResizeObserver(sync).observe(header);
        }
    }

    if (App && App.addListener) {
        App.addListener('backButton', function (event) {
            if (event && event.canGoBack) {
                window.history.back();
                return;
            }

            if (App.minimizeApp) {
                App.minimizeApp();
                return;
            }

            if (App.exitApp) {
                App.exitApp();
            }
        });
    }

    function readLastCount() {
        var raw = window.localStorage.getItem(lastCountKey);
        var value = Number(raw);
        return Number.isFinite(value) ? value : 0;
    }

    async function applyIconBadge(count) {
        if (!LocalNotifications) {
            return;
        }

        try {
            if (count <= 0) {
                await LocalNotifications.cancel({ notifications: [{ id: 7101 }] });
                return;
            }

            await LocalNotifications.schedule({
                notifications: [{
                    id: 7101,
                    title: 'RadaTik',
                    body: count === 1 ? 'لديك تنبيه جديد' : 'لديك ' + count + ' تنبيهات غير مقروءة',
                    extra: { openUrl: openUrl },
                    smallIcon: 'ic_notification',
                    iconColor: brandColor,
                    badge: count,
                    autoCancel: false,
                    ongoing: false
                }]
            });
        } catch (error) {
            // Permission or plugin gaps should not break the portal.
        }
    }

    async function syncUnread() {
        if (!countUrl) {
            return;
        }

        try {
            var response = await fetch(countUrl, {
                method: 'GET',
                headers: { 'X-Requested-With': 'XMLHttpRequest' },
                credentials: 'same-origin'
            });
            if (!response.ok) {
                return;
            }

            var data = await response.json();
            var count = Number(data && data.count ? data.count : 0);
            if (!Number.isFinite(count) || count < 0) {
                count = 0;
            }

            var previous = readLastCount();
            window.localStorage.setItem(lastCountKey, String(count));
            if (count > 0 || previous > 0) {
                await applyIconBadge(count);
            }
        } catch (error) {
            // Retry on the next interval.
        }
    }

    function detectAppKind() {
        var ua = navigator.userAgent || '';
        var match = ua.match(/RadaTikNative\/([a-z]+)/i);
        if (match && match[1]) {
            return match[1].toLowerCase();
        }
        if (path.indexOf('/clientportal') === 0) {
            return 'client';
        }
        if (path.indexOf('/collectionpoint') === 0) {
            return 'collection';
        }
        if (path.indexOf('/employee') === 0 || path.indexOf('/companyemployee') === 0) {
            return 'employee';
        }
        if (path.indexOf('/networkmanager') === 0) {
            return 'company';
        }
        return 'client';
    }

    async function registerPushToken(token) {
        if (!token) {
            return;
        }

        try {
            var response = await fetch('/api/native/push/register', {
                method: 'POST',
                credentials: 'same-origin',
                headers: {
                    'Content-Type': 'application/json',
                    'X-Requested-With': 'XMLHttpRequest'
                },
                body: JSON.stringify({
                    token: token,
                    platform: platform || 'android',
                    appKind: detectAppKind()
                })
            });
            if (response.ok) {
                window.localStorage.setItem(registeredTokenKey, token);
            }
        } catch (error) {
            // Registration retries on the next launch.
        }
    }

    function openFromNotification(data) {
        var target = data && (data.openUrl || data.url);
        if (!target && openUrl) {
            target = openUrl;
        }
        if (target && window.location.pathname.toLowerCase().indexOf(String(target).toLowerCase()) !== 0) {
            window.location.assign(target);
        }
    }

    async function startPush() {
        if (!PushNotifications || !countUrl) {
            return;
        }

        try {
            if (PushNotifications.createChannel) {
                await PushNotifications.createChannel({
                    id: 'radatik_alerts',
                    name: 'تنبيهات RadaTik',
                    description: 'تصلك الإشعارات حتى عند إغلاق التطبيق',
                    importance: 5,
                    visibility: 1,
                    vibration: true
                });
            }

            var permission = PushNotifications.requestPermissions
                ? await PushNotifications.requestPermissions()
                : { receive: 'granted' };
            if (!permission || permission.receive !== 'granted') {
                return;
            }

            if (PushNotifications.addListener) {
                PushNotifications.addListener('registration', function (token) {
                    registerPushToken(token && token.value ? token.value : token);
                });
                PushNotifications.addListener('pushNotificationReceived', function (notification) {
                    syncUnread();
                    if (!LocalNotifications || !notification) {
                        return;
                    }

                    LocalNotifications.schedule({
                        notifications: [{
                            id: 7102,
                            title: notification.title || 'RadaTik',
                            body: notification.body || 'لديك تنبيه جديد',
                            extra: notification.data || { openUrl: openUrl },
                            smallIcon: 'ic_notification',
                            iconColor: brandColor
                        }]
                    }).catch(function () { });
                });
                PushNotifications.addListener('pushNotificationActionPerformed', function (event) {
                    var data = event && event.notification ? event.notification.data : null;
                    openFromNotification(data);
                });
            }

            await PushNotifications.register();
        } catch (error) {
            // Missing google-services.json should not break the portal.
        }
    }

    async function startLocalAlerts() {
        if (!countUrl || !LocalNotifications) {
            return;
        }

        try {
            if (LocalNotifications.requestPermissions) {
                await LocalNotifications.requestPermissions();
            }
        } catch (error) {
            return;
        }

        await syncUnread();
        window.setInterval(syncUnread, 30000);

        if (App && App.addListener) {
            App.addListener('appStateChange', function (state) {
                if (state && state.isActive) {
                    syncUnread();
                }
            });
        }

        if (LocalNotifications.addListener) {
            LocalNotifications.addListener('localNotificationActionPerformed', function (event) {
                var target = event && event.notification && event.notification.extra && event.notification.extra.openUrl;
                if (target && window.location.pathname.toLowerCase().indexOf(target.toLowerCase()) !== 0) {
                    window.location.assign(target);
                }
            });
        }
    }

    async function start() {
        markNativeChrome();
        await showStatusBarAboveApp();
        pinAppBar();
        await startLocalAlerts();
        await startPush();
    }

    start();
})();
