/* صورة هوية المشترك: التقاط من كاميرا الموبايل + ضغط تلقائي قبل الرفع. */
(function () {
    'use strict';
    if (window.__radtikNationalIdImage) return;
    window.__radtikNationalIdImage = true;

    var DEFAULT_MAX_BYTES = 2 * 1024 * 1024;
    var ALLOWED_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
    // من الأوضح إلى الأصغر: نتوقف عند أول نتيجة ضمن الحد.
    var STEPS = [[2560, 0.9], [2560, 0.8], [2000, 0.8], [1600, 0.75], [1280, 0.7], [1024, 0.6]];

    function formatSize(bytes) {
        return bytes >= 1024 * 1024
            ? (bytes / (1024 * 1024)).toFixed(1) + ' ميغابايت'
            : Math.max(1, Math.round(bytes / 1024)) + ' كيلوبايت';
    }

    function loadImage(file) {
        return new Promise(function (resolve, reject) {
            var url = URL.createObjectURL(file);
            var img = new Image();
            img.onload = function () { URL.revokeObjectURL(url); resolve(img); };
            img.onerror = function () { URL.revokeObjectURL(url); reject(new Error('decode')); };
            img.src = url;
        });
    }

    function renderJpeg(img, maxSide, quality) {
        return new Promise(function (resolve, reject) {
            var scale = Math.min(1, maxSide / Math.max(img.naturalWidth, img.naturalHeight));
            var canvas = document.createElement('canvas');
            canvas.width = Math.max(1, Math.round(img.naturalWidth * scale));
            canvas.height = Math.max(1, Math.round(img.naturalHeight * scale));
            var ctx = canvas.getContext('2d');
            if (!ctx) { reject(new Error('canvas')); return; }
            ctx.fillStyle = '#fff';
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            ctx.drawImage(img, 0, 0, canvas.width, canvas.height);
            canvas.toBlob(function (blob) {
                canvas.width = canvas.height = 0;
                if (blob) resolve(blob); else reject(new Error('encode'));
            }, 'image/jpeg', quality);
        });
    }

    async function prepare(file, maxBytes) {
        if (file.size <= maxBytes && ALLOWED_TYPES.indexOf(file.type) >= 0) return file;
        var img = await loadImage(file);
        for (var i = 0; i < STEPS.length; i++) {
            var blob = await renderJpeg(img, STEPS[i][0], STEPS[i][1]);
            if (blob.size <= maxBytes) {
                var name = (file.name || 'national-id').replace(/\.[^.]*$/, '') + '.jpg';
                return new File([blob], name, { type: 'image/jpeg' });
            }
        }
        throw new Error('size');
    }

    function setFile(input, file) {
        var transfer = new DataTransfer();
        transfer.items.add(file);
        input.files = transfer.files;
    }

    function setup(input) {
        var maxBytes = Number(input.getAttribute('data-max-bytes')) || DEFAULT_MAX_BYTES;
        var run = 0;
        var previewUrl = null;

        var tools = document.createElement('div');
        tools.className = 'mt-2';

        var preview = document.createElement('img');
        preview.alt = 'معاينة الصورة المختارة';
        preview.hidden = true;
        preview.style.cssText = 'max-width:100%;max-height:160px;border-radius:8px;margin-top:8px';

        var status = document.createElement('div');
        status.className = 'small mt-1';
        status.setAttribute('role', 'status');

        // زر الكاميرا لأجهزة اللمس فقط؛ على الحاسوب يفتح المتصفح اختيار ملف عادي.
        if (window.matchMedia && window.matchMedia('(any-pointer: coarse)').matches) {
            var camera = document.createElement('input');
            camera.type = 'file';
            camera.accept = 'image/*';
            camera.setAttribute('capture', 'environment');
            camera.hidden = true;

            var button = document.createElement('button');
            button.type = 'button';
            button.className = 'btn btn-outline-primary btn-sm w-100';
            button.innerHTML = '<i class="fas fa-camera"></i> التقاط صورة';
            button.addEventListener('click', function () { camera.click(); });
            camera.addEventListener('change', function () {
                var shot = camera.files && camera.files[0];
                if (shot) handle(shot);
                camera.value = '';
            });
            tools.appendChild(button);
            tools.appendChild(camera);
        }

        tools.appendChild(preview);
        tools.appendChild(status);
        (input.closest('label') || input).insertAdjacentElement('afterend', tools);

        function show(message, isError) {
            status.textContent = message;
            status.classList.toggle('text-danger', !!isError);
            status.classList.toggle('text-muted', !isError);
        }

        function clearPreview() {
            if (previewUrl) URL.revokeObjectURL(previewUrl);
            previewUrl = null;
            preview.hidden = true;
            preview.removeAttribute('src');
        }

        async function handle(file) {
            var current = ++run;
            clearPreview();
            input.dataset.nidBusy = '1';
            show('جارٍ تجهيز الصورة...');
            try {
                var ready = await prepare(file, maxBytes);
                if (current !== run) return;
                if (input.files[0] !== ready) setFile(input, ready);
                previewUrl = URL.createObjectURL(ready);
                preview.src = previewUrl;
                preview.hidden = false;
                show(ready === file
                    ? 'الصورة جاهزة (' + formatSize(file.size) + ').'
                    : 'تم ضغط الصورة من ' + formatSize(file.size) + ' إلى ' + formatSize(ready.size) + '.');
            } catch (err) {
                if (current !== run) return;
                input.value = '';
                show('تعذر تجهيز الصورة. جرّب صورة أخرى بصيغة JPG أو PNG أو WEBP.', true);
            } finally {
                if (current === run) delete input.dataset.nidBusy;
            }
        }

        input.addEventListener('change', function () {
            var file = input.files && input.files[0];
            if (file) { handle(file); return; }
            run++;
            delete input.dataset.nidBusy;
            clearPreview();
            show('');
        });
    }

    function init() {
        document.querySelectorAll('input.js-national-id-image').forEach(setup);
    }

    // لا نرسل النموذج قبل انتهاء الضغط، حتى لا تُرفع الصورة الأصلية الكبيرة.
    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (form.querySelector('.js-national-id-image[data-nid-busy]')) {
            e.preventDefault();
            e.stopImmediatePropagation();
            window.alert('جارٍ تجهيز الصورة، انتظر لحظة ثم أعد الحفظ.');
            return;
        }
        if (form.classList.contains('client-nid-remove') && !form.dataset.radatikConfirmed) {
            e.preventDefault();
            e.stopImmediatePropagation();
            const ask = window.radatikConfirm
                ? window.radatikConfirm({ title: 'حذف صورة الهوية', message: 'حذف صورة الهوية؟', danger: true, confirmLabel: 'حذف' })
                : Promise.resolve(window.confirm('حذف صورة الهوية؟'));
            ask.then(function (ok) {
                if (!ok) return;
                form.dataset.radatikConfirmed = '1';
                form.requestSubmit();
            });
            return;
        }
        if (form.classList.contains('client-nid-remove') && form.dataset.radatikConfirmed) {
            delete form.dataset.radatikConfirmed;
        }
    }, true);

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
    else init();
})();
