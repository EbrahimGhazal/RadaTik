/* global signalR, Chart, RadatikTime */
(function () {
  'use strict'

  var DAMASCUS_TZ = 'Asia/Damascus'
  function damascusDateTime(value) {
    if (typeof RadatikTime !== 'undefined' && RadatikTime && typeof RadatikTime.formatDateTime === 'function') {
      return RadatikTime.formatDateTime(value, true)
    }
    var d = value instanceof Date ? value : new Date(value)
    if (Number.isNaN(d.getTime())) return ''
    try {
      return new Intl.DateTimeFormat('en-GB', {
        timeZone: DAMASCUS_TZ,
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit',
        hour12: false
      }).format(d)
    } catch (e) {
      return d.toISOString()
    }
  }
  function damascusTime(value) {
    if (typeof RadatikTime !== 'undefined' && RadatikTime && typeof RadatikTime.formatTime === 'function') {
      return RadatikTime.formatTime(value, true)
    }
    var d = value instanceof Date ? value : new Date(value)
    if (Number.isNaN(d.getTime())) return ''
    try {
      return new Intl.DateTimeFormat('en-GB', {
        timeZone: DAMASCUS_TZ,
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit',
        hour12: false
      }).format(d)
    } catch (e) {
      return d.toISOString()
    }
  }

  function setBadge(el, text, tone) {
    if (!el) return
    el.textContent = text
    el.className = 'tm-pill text-center'
    if (tone === 'success') {
      el.style.borderColor = 'rgba(15,118,110,0.35)'
      el.style.background = 'rgba(15,118,110,0.12)'
      el.style.color = '#0F766E'
    } else if (tone === 'warning') {
      el.style.borderColor = 'rgba(217,119,6,0.35)'
      el.style.background = 'rgba(217,119,6,0.12)'
      el.style.color = '#b45309'
    } else if (tone === 'danger') {
      el.style.borderColor = 'rgba(220,38,38,0.35)'
      el.style.background = 'rgba(220,38,38,0.1)'
      el.style.color = '#b91c1c'
    } else if (tone === 'primary') {
      el.style.borderColor = 'rgba(15,118,110,0.4)'
      el.style.background = 'rgba(15,118,110,0.1)'
      el.style.color = '#0F766E'
    } else {
      el.style.borderColor = ''
      el.style.background = ''
      el.style.color = ''
    }
  }

  function setPill(el, text, ok) {
    if (!el) return
    el.textContent = text
    if (ok === true) {
      el.style.borderColor = 'rgba(15,118,110,0.35)'
      el.style.background = 'rgba(15,118,110,0.12)'
      el.style.color = '#0F766E'
    } else if (ok === false) {
      el.style.borderColor = 'rgba(220,38,38,0.3)'
      el.style.background = 'rgba(220,38,38,0.08)'
      el.style.color = '#b91c1c'
    } else {
      el.style.borderColor = ''
      el.style.background = ''
      el.style.color = ''
    }
  }

  function formatBytes(n) {
    if (typeof n !== 'number' || !isFinite(n) || n < 0) return '—'
    if (n < 1024) return Math.round(n) + ' B'
    if (n < 1024 * 1024) return (n / 1024).toFixed(1) + ' KB'
    if (n < 1024 * 1024 * 1024) return (n / (1024 * 1024)).toFixed(2) + ' MB'
    return (n / (1024 * 1024 * 1024)).toFixed(2) + ' GB'
  }

  function setLiveLocked(locked) {
    var panel = document.getElementById('client-traffic-live-panel')
    if (!panel) return
    panel.classList.toggle('is-locked', !!locked)
  }

  function setOverlayMessage(text) {
    var overlay = document.getElementById('traffic-chart-overlay')
    if (!overlay) return
    var span = overlay.querySelector('span')
    if (span) span.textContent = text
    overlay.classList.toggle('d-none', !text)
  }

  /**
   * بوابة اختبار السرعة + تشغيل نفس تقنية صفحة المدير (SignalR / mikrotik-traffic-mvc).
   * @param {object} trafficOpt خيارات initMikroTikTrafficMvc
   */
  window.initClientMyTraffic = function (trafficOpt) {
    var alertEl = document.getElementById('mikrotik-traffic-alert')
    var startBtn = document.getElementById('client-traffic-start-btn')
    var testStatusEl = document.getElementById('client-traffic-test-status')
    var readyHintEl = document.getElementById('client-traffic-ready-hint')
    var connBadge = document.getElementById('client-traffic-conn-badge')
    var progressWrap = document.getElementById('client-traffic-progress-wrap')
    var progressBar = document.getElementById('client-traffic-progress')
    var countdownEl = document.getElementById('client-traffic-countdown')
    var sessionPill = document.getElementById('client-traffic-session-pill')
    var ifacePill = document.getElementById('client-traffic-iface-pill')
    var monthlyEl = document.getElementById('client-traffic-monthly-download')
    var monthlyMetaEl = document.getElementById('client-traffic-monthly-meta')

    var testActive = false
    var activeUntilMs = 0
    var testDurationSec = 120
    var currentCharge = 50
    var currentCooldownMinutes = 60
    var isFreeTest = false
    var connectionReady = false
    var canStartByPolicy = false
    var statusTimer = null
    var countdownTimer = null
    var monthlySampleTimer = null
    var trafficCtl = null
    var liveStarted = false
    var mvcBooted = false
    var endingHandled = false

    function setError(msg) {
      if (!alertEl) return
      if (msg) {
        alertEl.textContent = msg
        alertEl.classList.remove('d-none')
      } else {
        alertEl.classList.add('d-none')
        alertEl.textContent = ''
      }
    }

    function updateStartButton() {
      if (!startBtn) return
      startBtn.disabled = !(canStartByPolicy && connectionReady)
      startBtn.textContent = 'بدء اختبار ' + testDurationSec + ' ثانية'
    }

    function updateCountdown() {
      if (!testActive || !activeUntilMs) {
        if (progressWrap) progressWrap.classList.add('d-none')
        return
      }
      var leftMs = Math.max(0, activeUntilMs - Date.now())
      var leftSec = Math.ceil(leftMs / 1000)
      if (progressWrap) progressWrap.classList.remove('d-none')
      if (countdownEl) {
        var m = Math.floor(leftSec / 60)
        var s = leftSec % 60
        countdownEl.textContent = m + ':' + String(s).padStart(2, '0')
      }
      var total = Math.max(1, testDurationSec)
      var pct = Math.max(0, Math.min(100, (leftSec / total) * 100))
      if (progressBar) progressBar.style.width = pct + '%'
      if (leftSec <= 0 && !endingHandled) {
        endingHandled = true
        testActive = false
        stopLive()
        setBadge(connBadge, 'انتهى الاختبار', 'secondary')
        setLiveLocked(true)
        setOverlayMessage('انتهى الاختبار — ابدأ اختباراً جديداً بعد فترة الانتظار')
        void refreshTestStatus()
      }
    }

    function stopLive() {
      if (trafficCtl && typeof trafficCtl.stop === 'function') {
        try {
          trafficCtl.stop()
        } catch (e) {}
      }
      trafficCtl = null
      liveStarted = false
    }

    function startLive() {
      if (liveStarted) return
      if (mvcBooted) {
        window.location.reload()
        return
      }
      if (typeof window.initMikroTikTrafficMvc !== 'function') {
        setError('تعذر تحميل محرك البث اللحظي. حدّث الصفحة.')
        return
      }
      setLiveLocked(false)
      setOverlayMessage('جاري فتح البث اللحظي…')
      setBadge(connBadge, 'متصل — قياس مباشر', 'success')
      endingHandled = false
      liveStarted = true
      mvcBooted = true
      try {
        trafficCtl = window.initMikroTikTrafficMvc(
          Object.assign(
            {
              mode: 'clientPortal',
              hideIfaceUi: true,
              showInsights: true,
            },
            trafficOpt || {}
          )
        )
      } catch (e) {
        liveStarted = false
        mvcBooted = false
        setError('تعذر بدء البث اللحظي.')
        setBadge(connBadge, 'تعذر الاتصال', 'danger')
      }
    }

    function ensureTimers() {
      if (!countdownTimer) {
        countdownTimer = window.setInterval(updateCountdown, 250)
      }
      if (!monthlySampleTimer) {
        monthlySampleTimer = window.setInterval(function () {
          // أثناء الاختبار: عيّنة live تحدّث العداد من PPP.
          // خارج الاختبار: test-status يحدّث العداد عند فتح الصفحة والجلسة متصلة.
          if (testActive) {
            void fetch(window.location.origin + '/api/client/traffic/live', {
              credentials: 'include',
              headers: { Accept: 'application/json' },
            }).catch(function () {})
          } else {
            void refreshTestStatus()
          }
        }, 12000)
      }
    }

    function setTestStatusText(text) {
      if (testStatusEl) testStatusEl.textContent = text
    }

    function applyMonthly(s) {
      if (monthlyEl) {
        monthlyEl.textContent = formatBytes(Number(s.monthlyDownloadBytes || 0))
      }
      if (monthlyMetaEl) {
        var month = s.monthlyDownloadMonthKey || '—'
        var reset = s.monthlyDownloadResetUtcIso
          ? damascusDateTime(s.monthlyDownloadResetUtcIso)
          : '1 من الشهر التالي'
        monthlyMetaEl.textContent = 'شهر ' + month + ' · التصفير التالي: ' + reset
      }
    }

    function applyConnection(s) {
      connectionReady = !!s.connectionReady || !!s.testActive
      setPill(
        sessionPill,
        s.sessionOnline ? 'الجلسة: متصل' : 'الجلسة: غير متصل',
        s.sessionOnline ? true : false
      )
      if (s.interfaceRunning) {
        setPill(ifacePill, 'الواجهة: ' + (s.interfaceName || 'تعمل'), true)
      } else if (s.interfaceFound) {
        setPill(ifacePill, 'الواجهة: متوقفة' + (s.interfaceName ? ' (' + s.interfaceName + ')' : ''), false)
      } else {
        setPill(ifacePill, 'الواجهة: غير موجودة', false)
      }
      if (readyHintEl) {
        readyHintEl.textContent = s.connectionBlockReasonAr || ''
      }
    }

    async function refreshTestStatus() {
      try {
        var r = await fetch(window.location.origin + '/api/client/traffic/test-status', {
          credentials: 'include',
          headers: { Accept: 'application/json' },
        })
        if (!r.ok) throw new Error('statusFailed')
        var s = await r.json()
        var wasActive = testActive
        testActive = !!s.testActive
        currentCharge = Number(s.chargeAmount || 0)
        testDurationSec = Number(s.durationSeconds || 120)
        currentCooldownMinutes = Number(s.cooldownMinutes || Number(s.cooldownHours || 1) * 60)
        isFreeTest = !!s.isFreeTest || currentCharge <= 0
        canStartByPolicy = !!s.canStartTest
        if (s.activeUntilUtcIso) {
          activeUntilMs = new Date(s.activeUntilUtcIso).getTime()
        }

        applyMonthly(s)
        applyConnection(s)
        updateStartButton()

        if (s.testActive) {
          ensureTimers()
          setTestStatusText('الاختبار فعال حتى: ' + damascusTime(s.activeUntilUtcIso))
          setLiveLocked(false)
          if (!wasActive || !liveStarted) {
            startLive()
          }
          updateCountdown()
        } else if (s.canStartTest) {
          if (progressWrap) progressWrap.classList.add('d-none')
          stopLive()
          setLiveLocked(true)
          setOverlayMessage(
            connectionReady
              ? 'الحساب جاهز — ابدأ الاختبار لعرض المعدل اللحظي'
              : 'انتظر اتصال الحساب وواجهة PPPoE قبل بدء الاختبار'
          )
          setBadge(connBadge, connectionReady ? 'جاهز للبدء' : 'بانتظار الاتصال', connectionReady ? 'primary' : 'warning')
          setTestStatusText(
            connectionReady
              ? isFreeTest
                ? 'يمكنك بدء الاختبار الآن (مجاني لأول مرة اليوم).'
                : 'يمكنك بدء اختبار جديد الآن (التكلفة ' + currentCharge.toLocaleString() + ' ل.س).'
              : 'لا يمكن البدء قبل اتصال الحساب وتشغيل واجهته.'
          )
        } else {
          if (progressWrap) progressWrap.classList.add('d-none')
          stopLive()
          setLiveLocked(true)
          setOverlayMessage('فترة انتظار قبل اختبار جديد')
          setBadge(connBadge, 'فترة انتظار', 'secondary')
          setTestStatusText(
            s.nextEligibleUtcIso
              ? 'الاختبار التالي متاح عند: ' + damascusDateTime(s.nextEligibleUtcIso)
              : 'انتظر قبل بدء اختبار جديد.'
          )
        }
      } catch (e) {
        setTestStatusText('تعذر جلب حالة الاختبار حالياً.')
      }
    }

    if (startBtn) {
      startBtn.addEventListener('click', async function () {
        if (!connectionReady) {
          setError('الحساب غير متصل أو واجهته لا تعمل. تأكد أن الاشتراك أونلاين ثم أعد المحاولة.')
          return
        }
        var msg = isFreeTest
          ? 'الاختبار الأول اليوم مجاني ومدته ' +
            testDurationSec +
            ' ثانية. أثناء الاختبار شغّل تحميلاً أو فيديو لقياس السحبة. هل تريد المتابعة؟'
          : 'سيتم حسم ' +
            currentCharge.toLocaleString() +
            ' ل.س جديدة لبدء اختبار ' +
            testDurationSec +
            ' ثانية. هل تريد المتابعة؟'
        const confirmed = window.radatikConfirm
          ? await window.radatikConfirm({
              title: 'بدء اختبار السرعة',
              message: msg,
              confirmLabel: 'بدء الاختبار'
            })
          : window.confirm(msg)
        if (!confirmed) return
        startBtn.disabled = true
        try {
          var r = await fetch(window.location.origin + '/api/client/traffic/start-test', {
            method: 'POST',
            credentials: 'include',
            headers: { Accept: 'application/json' },
          })
          if (r.status === 402) throw new Error('insufficient')
          if (r.status === 409) throw new Error('cooldown')
          if (r.status === 422) {
            var body = null
            try {
              body = await r.json()
            } catch (e2) {}
            throw new Error('notReady:' + ((body && body.message) || 'الحساب أو الواجهة غير جاهزين'))
          }
          if (!r.ok) throw new Error('startFailed')
          setError('')
          endingHandled = false
          await refreshTestStatus()
          ensureTimers()
          startLive()
        } catch (e) {
          var errMsg = e && e.message ? String(e.message) : ''
          if (errMsg === 'insufficient') {
            setError('رصيدك غير كافٍ. يلزم ' + currentCharge.toLocaleString() + ' ل.س جديدة لبدء الاختبار.')
          } else if (errMsg === 'cooldown') {
            setError(
              'لا يمكنك بدء اختبار جديد الآن. حاول بعد ' + currentCooldownMinutes + ' دقيقة من آخر اختبار.'
            )
          } else if (errMsg.indexOf('notReady:') === 0) {
            setError(errMsg.slice('notReady:'.length))
          } else {
            setError('تعذر بدء الاختبار حالياً.')
          }
        } finally {
          await refreshTestStatus()
        }
      })
    }

    setLiveLocked(true)
    setOverlayMessage('جاري التحقق من اتصال الحساب…')
    ensureTimers()
    refreshTestStatus()
    statusTimer = window.setInterval(function () {
      void refreshTestStatus()
    }, 5000)
  }
})()
