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

    var page = document.querySelector(".mt-prog-page[data-mt-boards]");
    if (!page) return;

    var boards = [];
    try {
        boards = JSON.parse(page.getAttribute("data-mt-boards") || "[]");
    } catch (e) {
        boards = [];
    }

    var boardSelect = page.querySelector("[name='BoardKey']");
    var modelInput = page.querySelector("[name='BoardModel']");
    var etherInput = page.querySelector("[name='EtherCount']");
    var sfpInput = page.querySelector("[name='SfpCount']");
    var sfpPlusInput = page.querySelector("[name='SfpPlusCount']");
    var wifiInput = page.querySelector("[name='WifiCount']");
    var wifiPackageInput = page.querySelector("[name='WifiPackage']");
    var wanInput = page.querySelector("[name='Wans[0].Interface']");
    var lanInput = page.querySelector("[name='lanPortsCsv']");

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

    function applyBoard() {
        if (!boardSelect) return;
        var key = boardSelect.value;
        var board = boards.find(function (item) { return item.key === key || item.Key === key; });
        if (!board) return;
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
        if (lanInput) lanInput.value = ports.filter(function (port) { return port !== wan; }).join(",");
    }

    if (boardSelect) {
        boardSelect.addEventListener("change", applyBoard);
    }
})();
