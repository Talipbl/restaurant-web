(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');
    var costReportApi = restaurant.inventory.controllers.costReport;

    var table = document.getElementById('costTrendTable');
    var tableBody = document.getElementById('costTrendTableBody');
    var emptyMessage = document.getElementById('costTrendEmptyMessage');
    var fromDateInput = document.getElementById('FromDateInput');
    var toDateInput = document.getElementById('ToDateInput');
    var historyModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('costHistoryModal'));

    // bkz. ABP'nin global datepicker enhancer'ı input[type=date] alanını sayfa culture'ının kısa
    // tarih formatına çevirip type="text" yapıyor - .value okuması ISO formatı DEĞİL, bootstrap-
    // datepicker'ın kendi API'siyle okunur/yazılır (Ingredients/Index.js'teki aynı desen).
    function getIsoDateValue(inputId) {
        var date = $('#' + inputId).datepicker('getDate');
        if (!date) return null;
        var year = date.getFullYear();
        var month = String(date.getMonth() + 1).padStart(2, '0');
        var day = String(date.getDate()).padStart(2, '0');
        return year + '-' + month + '-' + day;
    }

    function setIsoDateValue(inputId, isoValue) {
        var $input = $('#' + inputId);
        if (!isoValue) {
            $input.datepicker('clearDates');
            return;
        }
        var parts = isoValue.split('-');
        var date = new Date(parseInt(parts[0], 10), parseInt(parts[1], 10) - 1, parseInt(parts[2], 10));
        $input.datepicker('setDate', date);
    }

    function todayAsInputDate() {
        return new Date().toISOString().substring(0, 10);
    }

    function daysAgoAsInputDate(days) {
        var d = new Date();
        d.setDate(d.getDate() - days);
        return d.toISOString().substring(0, 10);
    }

    function escapeHtml(value) {
        return String(value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function formatMoney(value, currency) {
        return currency + ' ' + (parseFloat(value) || 0).toFixed(2);
    }

    function deltaClass(delta) {
        if (delta > 0) return 'text-danger';
        if (delta < 0) return 'text-success';
        return '';
    }

    function currentDateRangeInput() {
        return {
            fromDate: getIsoDateValue('FromDateInput'),
            toDate: getIsoDateValue('ToDateInput')
        };
    }

    function renderRows(items) {
        return items.map(function (item) {
            var pct = item.percentageChange;
            var pctText = (pct === null || pct === undefined) ? '-' : (pct > 0 ? '+' : '') + pct.toFixed(1) + '%';
            var name = escapeHtml(item.ingredientName);
            var code = escapeHtml(item.ingredientCode);

            return '<tr>' +
                '<td>' + name + ' (' + code + ')</td>' +
                '<td>' + formatMoney(item.oldestCost, item.currency) + '</td>' +
                '<td>' + formatMoney(item.latestCost, item.currency) + '</td>' +
                '<td class="' + deltaClass(item.delta) + '">' + (item.delta > 0 ? '+' : '') + item.delta.toFixed(2) + '</td>' +
                '<td class="' + deltaClass(item.delta) + '">' + pctText + '</td>' +
                '<td><button type="button" class="btn btn-outline-primary btn-sm view-history-btn" data-id="' + item.ingredientDefinitionId + '" data-name="' + name + '">' +
                '<i class="fa fa-clock-rotate-left"></i> ' + l('ViewHistory') + '</button></td>' +
                '</tr>';
        }).join('');
    }

    function loadCostTrend() {
        costReportApi.getMostInflatedIngredients(currentDateRangeInput()).then(function (result) {
            if (!result || result.length === 0) {
                table.classList.add('d-none');
                tableBody.innerHTML = '';
                emptyMessage.classList.remove('d-none');
                return;
            }

            emptyMessage.classList.add('d-none');
            table.classList.remove('d-none');
            tableBody.innerHTML = renderRows(result);
            wireHistoryButtons();
        });
    }

    function renderHistoryTable(rows) {
        if (rows.length === 0) {
            return '<div class="text-muted">' + l('NoCostTrendDataFound') + '</div>';
        }

        var html = '<table class="table table-sm"><thead><tr>' +
            '<th>' + l('ChangedAt') + '</th><th>' + l('OldUnitCost') + '</th><th>' + l('NewUnitCost') + '</th><th>' + l('Source') + '</th>' +
            '</tr></thead><tbody>';

        rows.forEach(function (row) {
            var source = row.referenceNumber
                ? escapeHtml(row.referenceNumber)
                : (row.transactionType ? escapeHtml(row.transactionType) : l('ManualEdit'));

            html += '<tr>' +
                '<td>' + new Date(row.changedAt).toLocaleString() + '</td>' +
                '<td>' + formatMoney(row.oldUnitCost, row.currency) + '</td>' +
                '<td>' + formatMoney(row.newUnitCost, row.currency) + '</td>' +
                '<td>' + source + '</td>' +
                '</tr>';
        });

        html += '</tbody></table>';
        return html;
    }

    function openHistoryModal(ingredientDefinitionId, ingredientName) {
        document.getElementById('CostHistoryModal_Title').textContent = ingredientName;
        document.getElementById('CostHistoryModal_Body').innerHTML = '';

        costReportApi.getIngredientCostHistory(ingredientDefinitionId, currentDateRangeInput()).then(function (result) {
            document.getElementById('CostHistoryModal_Body').innerHTML = renderHistoryTable(result || []);
        });

        historyModal.show();
    }

    function wireHistoryButtons() {
        document.querySelectorAll('.view-history-btn').forEach(function (btn) {
            btn.addEventListener('click', function () {
                openHistoryModal(btn.dataset.id, btn.dataset.name);
            });
        });
    }

    document.getElementById('refreshCostTrendButton').addEventListener('click', loadCostTrend);

    // bootstrap-datepicker takvimden seçimde her zaman native 'change' tetiklemeyebiliyor,
    // kendi 'changeDate' event'ini de dinliyoruz (Ingredients/Index.js'teki aynı desen).
    $(fromDateInput).on('change changeDate', loadCostTrend);
    $(toDateInput).on('change changeDate', loadCostTrend);

    // Varsayılan aralık: son 30 gün.
    setIsoDateValue('FromDateInput', daysAgoAsInputDate(30));
    setIsoDateValue('ToDateInput', todayAsInputDate());

    loadCostTrend();
})();
