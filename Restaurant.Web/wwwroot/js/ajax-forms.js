(function () {
    'use strict';

    function serializeForm(form) {
        var params = new URLSearchParams();
        new FormData(form).forEach(function (value, key) {
            params.append(key, value);
        });
        return params.toString();
    }

    function setBusy(form, busy) {
        var submitButton = form.querySelector('button[type="submit"]');
        if (submitButton) {
            submitButton.disabled = busy;
        }
    }

    function wireForm(form) {
        if (form.dataset.ajaxWired === 'true') {
            return;
        }
        form.dataset.ajaxWired = 'true';

        form.addEventListener('submit', function (e) {
            e.preventDefault();
            setBusy(form, true);

            abp.ajax({
                url: form.action,
                type: 'POST',
                dataType: 'text',
                contentType: 'application/x-www-form-urlencoded; charset=UTF-8',
                data: serializeForm(form),
                abpHandleError: false
            }).then(function () {
                window.location.reload();
            }).catch(function (error) {
                setBusy(form, false);
                abp.message.error((error && error.message) || 'Beklenmeyen bir hata oluştu.');
            });
        });
    }

    function wireAll() {
        document.querySelectorAll('form.ajax-form').forEach(wireForm);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', wireAll);
    } else {
        wireAll();
    }
})();
