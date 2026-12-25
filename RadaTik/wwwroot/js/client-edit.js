(function () {
    'use strict';

    var cfg = window.ClientEditPage || {};
    var map = null;
    var marker = null;
    var streetLayer = null;
    var satLayer = null;
    var coordsPanel = null;
    var mtOpen = !!cfg.applyMikroTik;

    function syncSenderInfo() {
        var select = document.getElementById('receiverSelect');
        var sender = document.getElementById('senderInfo');
        if (!select || !sender) return;
        var opt = select.options[select.selectedIndex];
        sender.value = (opt && opt.getAttribute('data-sector')) || '—';
    }

    function rebuildReceivers(sectorId) {
        var select = document.getElementById('receiverSelect');
        if (!select) return;
        var current = select.value;
        var list = cfg.receivers || [];
        var filtered = !sectorId
            ? list
            : list.filter(function (r) { return String(r.sectorId || '') === String(sectorId); });

        select.innerHTML = '';
        var empty = document.createElement('option');
        empty.value = '';
        empty.textContent = 'اختر المستقبل (اختياري)';
        select.appendChild(empty);

        filtered.forEach(function (r) {
            var opt = document.createElement('option');
            opt.value = String(r.id);
            opt.textContent = r.name;
            opt.setAttribute('data-sector-id', r.sectorId == null ? '' : String(r.sectorId));
            opt.setAttribute('data-sector', r.sectorName || '—');
            if (String(r.id) === String(current)) opt.selected = true;
            select.appendChild(opt);
        });
        syncSenderInfo();
    }

    function setMarker(lat, lng, fly) {
        if (!map || !isFinite(lat) || !isFinite(lng)) return;
        if (marker) {
            marker.setLatLng([lat, lng]);
        } else {
            marker = L.marker([lat, lng], { draggable: true }).addTo(map);
            marker.on('dragend', function () {
                var p = marker.getLatLng();
                if (coordsPanel) coordsPanel.notifyMapSelection(p.lat, p.lng);
            });
        }
        if (fly) map.flyTo([lat, lng], Math.max(map.getZoom(), 16), { duration: 0.45 });
    }

    function initMap() {
        var el = document.getElementById('clientEditMap');
        if (!el || typeof L === 'undefined') return;

        streetLayer = L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; OpenStreetMap'
        });
        satLayer = L.tileLayer(
            'https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}',
            { maxZoom: 19, attribution: 'Esri' }
        );

        map = L.map(el, { center: [cfg.initLat || 35.52, cfg.initLng || 35.78], zoom: cfg.hasSavedCoords ? 16 : 12 });
        streetLayer.addTo(map);

        if (cfg.hasSavedCoords) setMarker(cfg.initLat, cfg.initLng, false);

        map.on('click', function (e) {
            setMarker(e.latlng.lat, e.latlng.lng, false);
            if (coordsPanel) coordsPanel.notifyMapSelection(e.latlng.lat, e.latlng.lng);
        });

        document.querySelectorAll('.map-type-btn').forEach(function (btn) {
            btn.addEventListener('click', function () {
                document.querySelectorAll('.map-type-btn').forEach(function (b) { b.classList.remove('active'); });
                btn.classList.add('active');
                var type = btn.getAttribute('data-map-type');
                if (type === 'satellite') {
                    map.removeLayer(streetLayer);
                    if (!map.hasLayer(satLayer)) satLayer.addTo(map);
                } else {
                    map.removeLayer(satLayer);
                    if (!map.hasLayer(streetLayer)) streetLayer.addTo(map);
                }
            });
        });

        setTimeout(function () { map.invalidateSize(); }, 200);
    }

    function setMikroTikOpen(open) {
        mtOpen = !!open;
        var panel = document.getElementById('mikroTikEditPanel');
        var flag = document.getElementById('applyMikroTikChanges');
        var label = document.querySelector('.js-mt-btn-label');
        if (panel) panel.classList.toggle('d-none', !mtOpen);
        if (flag) {
            if (flag.type === 'checkbox') flag.checked = mtOpen;
            else flag.value = mtOpen ? 'true' : 'false';
        }
        if (label) label.textContent = mtOpen ? 'إخفاء تعديل المايكروتك' : 'تعديل بيانات المايكروتك';
        document.querySelectorAll('.js-mikrotik-hint-off').forEach(function (el) {
            el.classList.toggle('d-none', mtOpen);
        });
        document.querySelectorAll('.js-mikrotik-hint-on').forEach(function (el) {
            el.classList.toggle('d-none', !mtOpen);
        });
        syncMikroTikHiddenFields();
    }

    function unlockCredentialField(el) {
        if (!el) return;
        el.removeAttribute('readonly');
    }

    function restoreUntouchedMikroTikUserName() {
        var userName = document.getElementById('mtUserName');
        if (!userName) return;
        // بعد تعديل المدير نُبقي النص كما كُتب، بما فيه حالة الأحرف. مايكروتك يفرّق بينها.
        if (userName.getAttribute('data-user-edited') === '1') return;
        var original = cfg.originalUserName || userName.getAttribute('data-original-username') || '';
        if (!original) return;
        userName.value = original;
    }

    function syncMikroTikHiddenFields() {
        if (!cfg.isAdmin) return;
        restoreUntouchedMikroTikUserName();
        var pairs = [
            ['mtUserName', 'hiddenUserName'],
            ['mtPassword', 'hiddenPassword'],
            ['mikrotikServerSelect', 'hiddenMikroTikServerId'],
            ['profileSelect', 'hiddenProfileId'],
            ['mtService', 'hiddenService'],
            ['mtAddress', 'hiddenAddress']
        ];
        if (!mtOpen) return;
        pairs.forEach(function (p) {
            var src = document.getElementById(p[0]);
            var dst = document.getElementById(p[1]);
            if (src && dst) dst.value = src.value;
        });
        var active = document.getElementById('mtIsActive');
        var hiddenActive = document.getElementById('hiddenIsActive');
        if (active && hiddenActive) hiddenActive.value = active.checked ? 'true' : 'false';
    }

    function wireMikroTikAjax() {
        var serverSelect = document.getElementById('mikrotikServerSelect');
        var profileSelect = document.getElementById('profileSelect');
        var receiverSelect = document.getElementById('receiverSelect');
        if (!serverSelect || !profileSelect) return;

        serverSelect.addEventListener('change', function () {
            var serverId = serverSelect.value;
            if (!serverId) return;
            profileSelect.innerHTML = '<option value="">جاري التحميل...</option>';
            fetch(cfg.profilesUrl + '?serverId=' + encodeURIComponent(serverId) + '&currentProfileId=' + encodeURIComponent(cfg.currentProfileId || ''))
                .then(function (r) { return r.json(); })
                .then(function (data) {
                    profileSelect.innerHTML = '<option value="">اختر البروفايل</option>';
                    (data || []).forEach(function (p) {
                        var opt = document.createElement('option');
                        opt.value = p.id;
                        opt.textContent = p.name;
                        if (String(p.id) === String(cfg.currentProfileId)) opt.selected = true;
                        profileSelect.appendChild(opt);
                    });
                    syncMikroTikHiddenFields();
                })
                .catch(function () {
                    profileSelect.innerHTML = '<option value="">تعذر التحميل</option>';
                });

            if (receiverSelect && cfg.receiversUrl) {
                fetch(cfg.receiversUrl + '?serverId=' + encodeURIComponent(serverId))
                    .then(function (r) { return r.json(); })
                    .then(function (data) {
                        // Keep sector filter source in sync when server changes
                        cfg.receivers = (data || []).map(function (x) {
                            return {
                                id: x.id,
                                name: x.name,
                                sectorId: x.sectorId || null,
                                sectorName: x.sectorName || '—'
                            };
                        });
                        var sectorSelect = document.getElementById('sectorSelect');
                        rebuildReceivers(sectorSelect ? sectorSelect.value : '');
                    })
                    .catch(function () { /* ignore */ });
            }
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        coordsPanel = window.MapCoordinatesPanel
            ? window.MapCoordinatesPanel.init({
                applyLocation: function (lat, lng, opts) {
                    setMarker(lat, lng, !!(opts && opts.fly));
                }
            })
            : null;

        initMap();

        var sectorSelect = document.getElementById('sectorSelect');
        if (sectorSelect) {
            if (cfg.selectedSectorId) sectorSelect.value = String(cfg.selectedSectorId);
            sectorSelect.addEventListener('change', function () {
                rebuildReceivers(sectorSelect.value);
            });
            rebuildReceivers(sectorSelect.value);
        }

        var receiverSelect = document.getElementById('receiverSelect');
        if (receiverSelect) {
            receiverSelect.addEventListener('change', syncSenderInfo);
            syncSenderInfo();
        }

        var applyBox = document.getElementById('applyMikroTikChanges');
        var btnOpen = document.getElementById('btnToggleMikroTikEdit');
        var btnClose = document.getElementById('btnCloseMikroTikEdit');
        if (applyBox && applyBox.type === 'checkbox') {
            mtOpen = !!applyBox.checked;
            applyBox.addEventListener('change', function () { setMikroTikOpen(applyBox.checked); });
        }
        if (btnOpen) btnOpen.addEventListener('click', function () { setMikroTikOpen(!mtOpen); });
        if (btnClose) btnClose.addEventListener('click', function () { setMikroTikOpen(false); });
        setMikroTikOpen(mtOpen);
        wireMikroTikAjax();

        document.querySelectorAll('.js-locked-cred').forEach(function (el) {
            el.addEventListener('focus', function () { unlockCredentialField(el); });
            el.addEventListener('pointerdown', function () { unlockCredentialField(el); });
        });

        var mtUserName = document.getElementById('mtUserName');
        if (mtUserName) {
            mtUserName.addEventListener('input', function () {
                mtUserName.setAttribute('data-user-edited', '1');
            });
        }

        document.querySelectorAll('.js-mt-field').forEach(function (el) {
            el.addEventListener('change', syncMikroTikHiddenFields);
            el.addEventListener('input', syncMikroTikHiddenFields);
        });

        var form = document.getElementById('clientEditForm');
        if (form) {
            form.addEventListener('submit', function () {
                syncMikroTikHiddenFields();
            });
        }
    });
})();
