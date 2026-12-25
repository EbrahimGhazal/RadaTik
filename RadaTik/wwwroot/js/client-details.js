(function () {
    'use strict';

    var cfg = window.ClientDetailsPage || {};
    var el = document.getElementById('clientDetailsMap');
    if (!el || typeof L === 'undefined' || !cfg.hasSavedCoords) {
        return;
    }

    var lat = Number(cfg.initLat);
    var lng = Number(cfg.initLng);
    if (!isFinite(lat) || !isFinite(lng)) {
        return;
    }

    var map = L.map(el, { center: [lat, lng], zoom: 16, scrollWheelZoom: false });
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap'
    }).addTo(map);
    L.marker([lat, lng]).addTo(map);

    setTimeout(function () {
        map.invalidateSize();
    }, 120);
})();
