/**
 * تأكيد منظّم قبل العمليات المالية وأوامر MikroTik.
 * يعرض المشترك والمبلغ والراوتر، ويركّز زر الإلغاء افتراضياً.
 */
(function () {
    'use strict';

    const MODAL_ID = 'radatikConfirmModal';
    let pending = null;
    let dialogSession = 0;
    let closingSession = 0;

    function ensureModal() {
        let modal = document.getElementById(MODAL_ID);
        if (modal) {
            return modal;
        }

        modal = document.createElement('div');
        modal.id = MODAL_ID;
        modal.className = 'modal fade radatik-confirm';
        modal.tabIndex = -1;
        modal.setAttribute('aria-labelledby', MODAL_ID + 'Title');
        modal.setAttribute('aria-hidden', 'true');
        modal.innerHTML = [
            '<div class="modal-dialog modal-dialog-centered">',
            '  <div class="modal-content">',
            '    <div class="modal-header">',
            '      <h5 class="modal-title" id="' + MODAL_ID + 'Title"></h5>',
            '      <button type="button" class="btn-close" data-radatik-confirm-cancel aria-label="إلغاء"></button>',
            '    </div>',
            '    <div class="modal-body">',
            '      <p class="radatik-confirm__message" data-radatik-confirm-message></p>',
            '      <dl class="radatik-confirm__facts" data-radatik-confirm-facts></dl>',
            '    </div>',
            '    <div class="modal-footer">',
            '      <button type="button" class="btn btn-outline-secondary" data-radatik-confirm-cancel>إلغاء</button>',
            '      <button type="button" class="btn btn-primary" data-radatik-confirm-ok>تنفيذ</button>',
            '    </div>',
            '  </div>',
            '</div>'
        ].join('');
        document.body.appendChild(modal);

        modal.addEventListener('click', function (event) {
            const target = event.target;
            if (!(target instanceof Element)) {
                return;
            }
            if (target.closest('[data-radatik-confirm-cancel]')) {
                finish(false);
            } else if (target.closest('[data-radatik-confirm-ok]')) {
                finish(true);
            }
        });

        modal.addEventListener('hidden.bs.modal', function () {
            if (closingSession !== 0) {
                const closed = closingSession;
                closingSession = 0;
                if (!pending || pending.session !== closed) {
                    return;
                }
            }
            if (pending && pending.session === dialogSession) {
                finish(false);
            }
        });

        return modal;
    }

    function finish(ok) {
        if (!pending) {
            return;
        }
        const current = pending;
        pending = null;
        closingSession = current.session;
        const modalEl = document.getElementById(MODAL_ID);
        if (modalEl && window.bootstrap && bootstrap.Modal) {
            const instance = bootstrap.Modal.getInstance(modalEl);
            if (instance && modalEl.classList.contains('show')) {
                instance.hide();
            }
        }
        current.resolve(!!ok);
    }

    function renderFacts(list, facts) {
        list.innerHTML = '';
        (facts || []).forEach(function (fact) {
            if (!fact || !fact.value) {
                return;
            }
            const wrap = document.createElement('div');
            wrap.className = 'radatik-confirm__fact';
            const dt = document.createElement('dt');
            dt.textContent = fact.label || '';
            const dd = document.createElement('dd');
            dd.textContent = fact.value;
            wrap.appendChild(dt);
            wrap.appendChild(dd);
            list.appendChild(wrap);
        });
        list.hidden = list.children.length === 0;
    }

    function radatikConfirm(options) {
        const opts = options || {};
        if (!window.bootstrap || !bootstrap.Modal) {
            const lines = [opts.title, opts.message].concat((opts.facts || []).map(function (fact) {
                return (fact.label ? fact.label + ': ' : '') + (fact.value || '');
            }));
            return Promise.resolve(window.confirm(lines.filter(Boolean).join('\n')));
        }

        if (pending) {
            finish(false);
        }

        const modalEl = ensureModal();
        const title = modalEl.querySelector('.modal-title');
        const message = modalEl.querySelector('[data-radatik-confirm-message]');
        const facts = modalEl.querySelector('[data-radatik-confirm-facts]');
        const okBtn = modalEl.querySelector('[data-radatik-confirm-ok]');
        const cancelBtn = modalEl.querySelector('.modal-footer [data-radatik-confirm-cancel]');

        if (title) {
            title.textContent = opts.title || 'تأكيد العملية';
        }
        if (message) {
            message.textContent = opts.message || 'راجع التفاصيل قبل التنفيذ.';
            message.hidden = !opts.message;
        }
        if (facts) {
            renderFacts(facts, opts.facts);
        }
        if (okBtn) {
            okBtn.textContent = opts.confirmLabel || 'تنفيذ';
            okBtn.classList.toggle('btn-danger', !!opts.danger);
            okBtn.classList.toggle('btn-primary', !opts.danger);
        }

        return new Promise(function (resolve) {
            dialogSession += 1;
            pending = { resolve: resolve, session: dialogSession };
            const instance = bootstrap.Modal.getOrCreateInstance(modalEl, { backdrop: 'static', keyboard: true });
            modalEl.addEventListener('shown.bs.modal', function focusCancel() {
                modalEl.removeEventListener('shown.bs.modal', focusCancel);
                if (cancelBtn) {
                    cancelBtn.focus();
                }
            });
            instance.show();
        });
    }

    function readAmount(form, fieldName) {
        if (!fieldName) {
            return '';
        }
        const field = fieldName.charAt(0) === '#'
            ? form.querySelector(fieldName)
            : form.querySelector('[name="' + fieldName.replace(/"/g, '') + '"]');
        if (!field || !field.value) {
            return '';
        }
        const unit = form.getAttribute('data-confirm-amount-unit') || '';
        return unit ? (field.value + ' ' + unit) : field.value;
    }

    function factsFromElement(el) {
        const facts = [];
        const client = el.getAttribute('data-confirm-client');
        const amount = el.getAttribute('data-confirm-amount');
        const mikrotik = el.getAttribute('data-confirm-mikrotik');
        const detail = el.getAttribute('data-confirm-detail');
        if (client) {
            facts.push({ label: 'المشترك', value: client });
        }
        if (amount) {
            facts.push({ label: 'المبلغ', value: amount });
        }
        if (mikrotik) {
            facts.push({ label: 'MikroTik', value: mikrotik });
        }
        if (detail) {
            facts.push({ label: 'التفاصيل', value: detail });
        }
        return facts;
    }

    function optionsFromForm(form) {
        const facts = factsFromElement(form);
        const amountField = form.getAttribute('data-confirm-amount-from');
        const liveAmount = readAmount(form, amountField);
        if (liveAmount) {
            facts.push({ label: 'المبلغ', value: liveAmount });
        }
        const employeeSelect = form.querySelector('[name="payrollEmployeeId"]');
        if (employeeSelect && employeeSelect.selectedOptions.length && employeeSelect.value) {
            facts.push({ label: 'الموظف', value: employeeSelect.selectedOptions[0].textContent.trim() });
        }
        return {
            title: form.getAttribute('data-confirm-title') || 'تأكيد العملية',
            message: form.getAttribute('data-confirm-message') || '',
            confirmLabel: form.getAttribute('data-confirm-label') || 'تنفيذ',
            danger: form.getAttribute('data-confirm-danger') === 'true',
            facts: facts
        };
    }

    document.addEventListener('click', function (event) {
        const target = event.target;
        if (!(target instanceof Element)) {
            return;
        }
        const link = target.closest('a[data-radatik-confirm]');
        if (!link) {
            return;
        }
        if (link.dataset.radatikConfirmed === '1') {
            delete link.dataset.radatikConfirmed;
            return;
        }
        event.preventDefault();
        event.stopPropagation();
        radatikConfirm(optionsFromForm(link)).then(function (ok) {
            if (!ok) {
                return;
            }
            link.dataset.radatikConfirmed = '1';
            link.click();
        });
    }, true);

    document.addEventListener('submit', function (event) {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute('data-radatik-confirm')) {
            return;
        }
        if (form.dataset.radatikConfirmed === '1') {
            delete form.dataset.radatikConfirmed;
            return;
        }
        event.preventDefault();
        event.stopPropagation();
        radatikConfirm(optionsFromForm(form)).then(function (ok) {
            if (!ok) {
                return;
            }
            form.dataset.radatikConfirmed = '1';
            if (typeof form.requestSubmit === 'function') {
                form.requestSubmit();
            } else {
                form.submit();
            }
        });
    }, true);

    window.radatikConfirm = radatikConfirm;
})();
