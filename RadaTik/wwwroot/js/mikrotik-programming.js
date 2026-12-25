(function () {
    document.querySelectorAll("[data-copy-target]").forEach(function (btn) {
        btn.addEventListener("click", function () {
            var id = btn.getAttribute("data-copy-target");
            var el = id ? document.getElementById(id) : null;
            if (!el) return;
            navigator.clipboard.writeText(el.textContent || "").then(function () {
                btn.textContent = "تم النسخ";
                setTimeout(function () { btn.textContent = "نسخ"; }, 1500);
            });
        });
    });

    var hintPop = document.querySelector("[data-mt-hint-pop]");
    var hintTip = document.querySelector("[data-mt-hint-tip]");
    var openHintBtn = null;

    function closeHint() {
        if (!hintPop) return;
        hintPop.hidden = true;
        if (openHintBtn) {
            openHintBtn.classList.remove("is-open");
            openHintBtn.setAttribute("aria-expanded", "false");
            openHintBtn = null;
        }
    }

    function hideTip() {
        if (hintTip) hintTip.hidden = true;
    }

    function showTip(btn) {
        if (!hintTip || !btn) return;
        hintTip.textContent = (btn.getAttribute("data-mt-hint-title") || "") + " — " + (btn.getAttribute("data-mt-hint-body") || "");
        hintTip.hidden = false;
        var rect = btn.getBoundingClientRect();
        var top = rect.bottom + 8;
        var left = Math.min(window.innerWidth - hintTip.offsetWidth - 12, Math.max(12, rect.left - 8));
        hintTip.style.top = top + "px";
        hintTip.style.left = left + "px";
    }

    function openHint(btn) {
        if (!hintPop || !btn) return;
        hideTip();
        hintPop.querySelector("[data-mt-hint-pop-title]").textContent = btn.getAttribute("data-mt-hint-title") || "";
        hintPop.querySelector("[data-mt-hint-pop-body]").textContent = btn.getAttribute("data-mt-hint-body") || "";
        hintPop.hidden = false;
        if (openHintBtn && openHintBtn !== btn) {
            openHintBtn.classList.remove("is-open");
            openHintBtn.setAttribute("aria-expanded", "false");
        }
        openHintBtn = btn;
        btn.classList.add("is-open");
        btn.setAttribute("aria-expanded", "true");
    }

    document.querySelectorAll("[data-mt-hint]").forEach(function (btn) {
        btn.addEventListener("click", function (event) {
            event.preventDefault();
            event.stopPropagation();
            if (openHintBtn === btn && hintPop && !hintPop.hidden) closeHint();
            else openHint(btn);
        });
        btn.addEventListener("mouseenter", function () {
            if (window.matchMedia("(hover: hover) and (pointer: fine)").matches) showTip(btn);
        });
        btn.addEventListener("mouseleave", function () {
            hideTip();
        });
        btn.addEventListener("focus", function () { showTip(btn); });
        btn.addEventListener("blur", function () { hideTip(); });
    });

    if (hintPop) {
        hintPop.addEventListener("click", function (event) {
            if (event.target === hintPop || event.target.closest("[data-mt-hint-close]")) closeHint();
        });
        document.addEventListener("keydown", function (event) {
            if (event.key === "Escape") {
                closeHint();
                hideTip();
            }
        });
    }

    var page = document.querySelector(".mt-prog-page[data-mt-boards]");
    if (!page) return;

    var boards = [];
    try {
        boards = JSON.parse(page.getAttribute("data-mt-boards") || "[]");
    } catch (e) {
        boards = [];
    }

    var form = page.querySelector("[data-mt-wizard]");
    var boardSelect = page.querySelector("[name='BoardKey']");
    var modelInput = page.querySelector("[name='BoardModel']");
    var etherInput = page.querySelector("[name='EtherCount']");
    var sfpInput = page.querySelector("[name='SfpCount']");
    var sfpPlusInput = page.querySelector("[name='SfpPlusCount']");
    var wifiInput = page.querySelector("[name='WifiCount']");
    var wifiPackageInput = page.querySelector("[name='WifiPackage']");
    var wanInput = page.querySelector("[name='Wans[0].Interface']");
    var wanMode = page.querySelector("[data-mt-wan-mode]");
    var lanInput = page.querySelector("[name='lanPortsCsv']");
    var lanManual = page.querySelector("[data-mt-lan-manual]");
    var portPicker = page.querySelector("[data-mt-port-picker]");
    var steps = Array.prototype.slice.call(page.querySelectorAll("[data-mt-step]"));
    var labels = Array.prototype.slice.call(page.querySelectorAll("[data-mt-step-label]"));
    var backBtn = page.querySelector("[data-mt-back]");
    var nextBtn = page.querySelector("[data-mt-next]");
    var submitBtn = page.querySelector("[data-mt-submit]");
    var stepError = page.querySelector("[data-mt-step-error]");
    var currentStep = 1;

    function wiredPortsFromCounts() {
        var ports = [];
        var ethers = Number(etherInput && etherInput.value ? etherInput.value : 0);
        var sfps = Number(sfpInput && sfpInput.value ? sfpInput.value : 0);
        var sfpPlus = Number(sfpPlusInput && sfpPlusInput.value ? sfpPlusInput.value : 0);
        for (var i = 1; i <= ethers; i++) ports.push("ether" + i);
        for (var s = 1; s <= sfps; s++) ports.push("sfp" + s);
        for (var p = 1; p <= sfpPlus; p++) ports.push("sfp-sfpplus" + p);
        return ports;
    }

    function wiredPorts(board) {
        var ports = [];
        var ethers = Number(board.etherCount ?? board.EtherCount ?? 0);
        var sfps = Number(board.sfpCount ?? board.SfpCount ?? 0);
        var sfpPlus = Number(board.sfpPlusCount ?? board.SfpPlusCount ?? 0);
        for (var i = 1; i <= ethers; i++) ports.push("ether" + i);
        for (var s = 1; s <= sfps; s++) ports.push("sfp" + s);
        for (var p = 1; p <= sfpPlus; p++) ports.push("sfp-sfpplus" + p);
        return ports;
    }

    function selectedLan() {
        return (lanInput && lanInput.value ? lanInput.value : "")
            .split(",")
            .map(function (item) { return item.trim(); })
            .filter(Boolean);
    }

    function setLan(ports) {
        var value = ports.join(",");
        if (lanInput) lanInput.value = value;
        if (lanManual) lanManual.value = value;
    }

    function renderPorts() {
        if (!portPicker) return;
        var ports = wiredPortsFromCounts();
        var wan = wanInput ? wanInput.value.trim() : "";
        var selected = selectedLan();
        portPicker.innerHTML = "";
        ports.forEach(function (port) {
            var label = document.createElement("label");
            label.className = "mt-prog-port" + (port === wan ? " is-wan" : "");
            var box = document.createElement("input");
            box.type = "checkbox";
            box.value = port;
            box.disabled = port === wan;
            box.checked = port !== wan && selected.indexOf(port) !== -1;
            box.addEventListener("change", function () {
                var next = Array.prototype.slice.call(portPicker.querySelectorAll("input:checked")).map(function (el) { return el.value; });
                setLan(next);
            });
            label.appendChild(box);
            label.appendChild(document.createTextNode(port === wan ? port + " إنترنت" : port));
            portPicker.appendChild(label);
        });
        var nextSelected = selected.filter(function (port) { return port !== wan && ports.indexOf(port) !== -1; });
        if (nextSelected.length === 0) {
            nextSelected = ports.filter(function (port) { return port !== wan; });
        }
        setLan(nextSelected);
        Array.prototype.slice.call(portPicker.querySelectorAll("input")).forEach(function (box) {
            box.checked = nextSelected.indexOf(box.value) !== -1;
        });
    }

    function applyBoard() {
        if (!boardSelect) return;
        var key = boardSelect.value;
        var board = boards.find(function (item) { return item.key === key || item.Key === key; });
        if (!board) {
            renderPorts();
            return;
        }
        if (modelInput) modelInput.value = board.displayName || board.DisplayName || modelInput.value;
        if (etherInput) etherInput.value = board.etherCount ?? board.EtherCount ?? etherInput.value;
        if (sfpInput) sfpInput.value = board.sfpCount ?? board.SfpCount ?? sfpInput.value;
        if (sfpPlusInput) sfpPlusInput.value = board.sfpPlusCount ?? board.SfpPlusCount ?? sfpPlusInput.value;
        if (wifiInput) wifiInput.value = board.wifiCount ?? board.WifiCount ?? wifiInput.value;
        if (wifiPackageInput) wifiPackageInput.value = board.wifiPackage ?? board.WifiPackage ?? wifiPackageInput.value;
        var ports = wiredPorts(board);
        var wan = ports.find(function (port) { return port.indexOf("sfp-sfpplus") === 0; })
            || ports.find(function (port) { return port.indexOf("sfp") === 0; })
            || ports[0]
            || "ether1";
        if (wanInput) wanInput.value = wan;
        setLan(ports.filter(function (port) { return port !== wan; }));
        renderPorts();
    }

    function wanModeValue() {
        if (!wanMode) return "1";
        return String(wanMode.value || "1");
    }

    function syncWanFields() {
        var mode = wanModeValue();
        if (form) form.setAttribute("data-wan-mode", mode);
        page.querySelectorAll("[data-mt-wan-static]").forEach(function (el) { el.hidden = false; });
        page.querySelectorAll("[data-mt-wan-pppoe]").forEach(function (el) { el.hidden = false; });
    }

    function syncRadius() {
        var on = Array.prototype.slice.call(page.querySelectorAll("[data-mt-radius-toggle]")).some(function (el) { return el.checked; });
        var box = page.querySelector("[data-mt-radius-fields]");
        if (form) form.setAttribute("data-radius", on ? "1" : "0");
        if (box) box.hidden = false;
    }

    function fieldValue(name) {
        var el = page.querySelector("[name='" + name + "']");
        if (!el) return "";
        if (el.type === "checkbox") return el.checked ? "نعم" : "لا";
        if (el.tagName === "SELECT") return el.options[el.selectedIndex] ? el.options[el.selectedIndex].text : el.value;
        return el.value || "";
    }

    function fillReview() {
        var box = page.querySelector("[data-mt-review]");
        if (!box) return;
        var rows = [
            ["المشروع", fieldValue("Title")],
            ["الجهاز", fieldValue("BoardModel") || fieldValue("BoardKey")],
            ["RouterOS", fieldValue("RouterOsMajor")],
            ["نوع الجهاز", fieldValue("TargetMode")],
            ["وضع التوليد", fieldValue("WorkMode")],
            ["منفذ الإنترنت", fieldValue("Wans[0].Interface")],
            ["طريقة الإنترنت", fieldValue("Wans[0].Mode")],
            ["منافذ المشتركين", fieldValue("lanPortsCsv")]
        ];
        if (page.querySelector("[data-mt-pppoe-block]")) {
            rows.push(["شبكة PPPoE", fieldValue("Pppoe.SubscriberCidr")]);
            rows.push(["فرض السرعة", fieldValue("SpeedMode")]);
        }
        if (page.querySelector("[data-mt-hotspot-block]")) {
            rows.push(["بوابة Hotspot", fieldValue("Hotspot.GatewayCidr")]);
            rows.push(["صفحة الدخول", fieldValue("Hotspot.ThemeKey")]);
        }
        box.innerHTML = rows.map(function (row) {
            return "<dt>" + row[0] + "</dt><dd>" + (row[1] || "—") + "</dd>";
        }).join("");
    }

    function showStep(step) {
        currentStep = step;
        steps.forEach(function (section) {
            var active = Number(section.getAttribute("data-mt-step")) === step;
            section.hidden = !active;
            section.classList.toggle("is-active", active);
        });
        labels.forEach(function (label) {
            var n = Number(label.getAttribute("data-mt-step-label"));
            label.classList.toggle("is-active", n === step);
            label.classList.toggle("is-done", n < step);
        });
        if (backBtn) backBtn.hidden = step === 1;
        if (nextBtn) nextBtn.hidden = step === steps.length;
        if (submitBtn) submitBtn.hidden = step !== steps.length;
        if (stepError) stepError.hidden = true;
        if (step === steps.length) fillReview();
        closeHint();
        window.scrollTo({ top: 0, behavior: "smooth" });
    }

    function validateStep(step) {
        var section = page.querySelector("[data-mt-step='" + step + "']");
        if (!section) return true;
        var missing = [];
        section.querySelectorAll("[data-mt-required]").forEach(function (el) {
            if (!el.value.trim()) missing.push(el);
        });
        var mode = wanModeValue();
        section.querySelectorAll("[data-mt-required-when]").forEach(function (el) {
            var when = el.getAttribute("data-mt-required-when");
            if ((when === "static" && mode === "2") || (when === "pppoe" && mode === "3")) {
                if (!el.value.trim()) missing.push(el);
            }
        });
        if (step === 2 && selectedLan().length === 0) missing.push(lanInput);
        if (missing.length) {
            if (stepError) {
                stepError.hidden = false;
                stepError.textContent = "أكمل الحقول المطلوبة في هذه الخطوة قبل المتابعة.";
            }
            if (missing[0] && missing[0].focus) missing[0].focus();
            return false;
        }
        return true;
    }

    if (boardSelect) boardSelect.addEventListener("change", applyBoard);
    [etherInput, sfpInput, sfpPlusInput].forEach(function (input) {
        if (input) input.addEventListener("change", renderPorts);
    });
    if (wanInput) wanInput.addEventListener("change", renderPorts);
    if (wanMode) {
        wanMode.addEventListener("change", syncWanFields);
        wanMode.addEventListener("input", syncWanFields);
    }
    if (form) {
        form.addEventListener("change", function (event) {
            var target = event.target;
            if (!target) return;
            if (target.matches("[data-mt-wan-mode]")) syncWanFields();
            if (target.matches("[data-mt-radius-toggle]")) syncRadius();
            if (target.matches("[name='BoardKey']")) applyBoard();
        });
    }
    if (window.jQuery) {
        window.jQuery(page).on("change select2:select select2:clear", "[data-mt-wan-mode]", syncWanFields);
        window.jQuery(page).on("change select2:select", "[name='BoardKey']", applyBoard);
        window.jQuery(page).on("change", "[data-mt-radius-toggle]", syncRadius);
    }
    page.querySelectorAll("[data-mt-radius-toggle]").forEach(function (el) {
        el.addEventListener("change", syncRadius);
    });
    if (lanManual) {
        lanManual.addEventListener("change", function () {
            setLan(lanManual.value.split(",").map(function (item) { return item.trim(); }).filter(Boolean));
            renderPorts();
        });
    }
    if (nextBtn) {
        nextBtn.addEventListener("click", function () {
            if (!validateStep(currentStep)) return;
            showStep(Math.min(steps.length, currentStep + 1));
        });
    }
    if (backBtn) {
        backBtn.addEventListener("click", function () {
            showStep(Math.max(1, currentStep - 1));
        });
    }
    if (form) {
        form.addEventListener("submit", function (event) {
            if (currentStep !== steps.length) {
                event.preventDefault();
                if (validateStep(currentStep)) showStep(currentStep + 1);
            }
        });
        form.addEventListener("keydown", function (event) {
            if (event.key === "Enter" && event.target && event.target.tagName !== "TEXTAREA" && currentStep !== steps.length) {
                event.preventDefault();
                if (validateStep(currentStep)) showStep(currentStep + 1);
            }
        });
    }

    renderPorts();
    syncWanFields();
    syncRadius();
    showStep(1);
})();
