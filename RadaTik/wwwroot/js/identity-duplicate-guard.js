/**
 * تنبيه تكرار الجوال/SID أثناء إدخال بيانات المشترك.
 * الاستخدام: IdentityDuplicateGuard.init({ phoneInputId, sidInputId, excludeClientId, checkPhoneUrl, checkSidUrl })
 */
(function (window) {
  'use strict';

  function el(id) {
    return id ? document.getElementById(id) : null;
  }

  function setAlert(box, kind, message) {
    if (!box) return;
    if (!kind || kind === 'none') {
      box.className = 'alert mt-2 d-none';
      box.textContent = '';
      return;
    }
    box.textContent = message || '';
    box.className = kind === 'samecompany'
      ? 'alert alert-danger mt-2'
      : 'alert alert-warning mt-2';
  }

  function setAck(wrap, box, show, keepChecked) {
    if (!wrap) return;
    if (show) {
      wrap.classList.remove('d-none');
    } else {
      wrap.classList.add('d-none');
      if (box && !keepChecked) box.checked = false;
    }
  }

  function fetchDup(url, onDone) {
    fetch(url, { credentials: 'same-origin' })
      .then(function (r) { return r.json(); })
      .then(onDone)
      .catch(function () { /* ignore network blips */ });
  }

  function init(options) {
    options = options || {};
    var phoneInput = el(options.phoneInputId || 'PhoneNumber');
    var sidInput = el(options.sidInputId || 'SID');
    var phoneAlert = el(options.phoneAlertId || 'phoneDupAlert');
    var sidAlert = el(options.sidAlertId || 'sidDupAlert');
    var ackWrap = el(options.ackWrapId || 'ackOtherCompanyPhoneWrap');
    var ackBox = el(options.ackBoxId || 'acknowledgeOtherCompanyPhone');
    var excludeId = options.excludeClientId || 0;
    var phoneUrl = options.checkPhoneUrl;
    var sidUrl = options.checkSidUrl;
    var needsAck = { phone: false, sid: false };

    function syncAck() {
      setAck(ackWrap, ackBox, needsAck.phone || needsAck.sid, true);
    }

    function runPhone() {
      if (!phoneInput || !phoneUrl) return;
      var phone = phoneInput.value || '';
      if (phone.replace(/\D/g, '').length < 8) {
        setAlert(phoneAlert, 'none');
        needsAck.phone = false;
        syncAck();
        return;
      }
      var url = phoneUrl + (phoneUrl.indexOf('?') >= 0 ? '&' : '?') +
        'phone=' + encodeURIComponent(phone) +
        (excludeId ? '&excludeClientId=' + excludeId : '');
      fetchDup(url, function (data) {
        if (!data || data.kind === 'none') {
          setAlert(phoneAlert, 'none');
          needsAck.phone = false;
        } else {
          setAlert(phoneAlert, data.kind, data.message);
          needsAck.phone = data.kind === 'othercompany';
          if (data.kind === 'samecompany') needsAck.phone = false;
        }
        syncAck();
      });
    }

    function runSid() {
      if (!sidInput || !sidUrl) return;
      var sid = (sidInput.value || '').trim();
      if (!/^\d{4,20}$/.test(sid)) {
        setAlert(sidAlert, 'none');
        needsAck.sid = false;
        syncAck();
        return;
      }
      var url = sidUrl + (sidUrl.indexOf('?') >= 0 ? '&' : '?') +
        'sid=' + encodeURIComponent(sid) +
        (excludeId ? '&excludeClientId=' + excludeId : '');
      fetchDup(url, function (data) {
        if (!data || data.kind === 'none') {
          setAlert(sidAlert, 'none');
          needsAck.sid = false;
        } else {
          setAlert(sidAlert, data.kind, data.message);
          needsAck.sid = data.kind === 'othercompany';
          if (data.kind === 'samecompany') needsAck.sid = false;
        }
        syncAck();
      });
    }

    if (phoneInput) {
      phoneInput.addEventListener('blur', runPhone);
      phoneInput.addEventListener('change', runPhone);
    }
    if (sidInput) {
      sidInput.addEventListener('blur', runSid);
      sidInput.addEventListener('change', runSid);
    }
  }

  window.IdentityDuplicateGuard = { init: init };
})(window);
