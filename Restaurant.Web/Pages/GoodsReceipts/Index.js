(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var goodsReceiptApi = restaurant.inventory.controllers.goodsReceipt;

    var purchaseOrderId = document.getElementById('GoodsReceiptsFilterPurchaseOrderId').value || null;

    // ABP'nin global datepicker enhancer'ı $(document).ready içinde çalışır - garanti altına
    // almak için burada da açıkça başlatılıyor (bkz. PurchaseOrders/Index.js'teki aynı gerekçe).
    abp.dom.initializers.initializeDatepickers($('#GoodsReceiptsFilterFromDate, #GoodsReceiptsFilterToDate'));

    function getIsoDateValue(inputId) {
        var date = $('#' + inputId).datepicker('getDate');
        if (!date) return null;
        var year = date.getFullYear();
        var month = String(date.getMonth() + 1).padStart(2, '0');
        var day = String(date.getDate()).padStart(2, '0');
        return year + '-' + month + '-' + day;
    }

    function filterInputAction() {
        var result = {};

        if (purchaseOrderId) result.purchaseOrderId = purchaseOrderId;

        var fromDate = getIsoDateValue('GoodsReceiptsFilterFromDate');
        var toDate = getIsoDateValue('GoodsReceiptsFilterToDate');

        if (fromDate) result.fromDate = fromDate;
        if (toDate) result.toDate = toDate;

        return result;
    }

    var dataTable = $('#goodsReceiptsTable').DataTable(
        abp.libs.datatables.normalizeConfiguration({
            serverSide: true,
            paging: true,
            order: [[1, 'desc']],
            searching: false,
            ajax: abp.libs.datatables.createAjax(goodsReceiptApi.getList, filterInputAction),
            columnDefs: [
                {
                    title: l('DocumentNumber'),
                    data: 'documentNumber'
                },
                {
                    title: l('ReceiptDate'),
                    data: 'receiptDate',
                    render: function (data) {
                        return data ? data.substring(0, 10) : '';
                    }
                },
                {
                    title: l('OrderNumber'),
                    data: 'purchaseOrderNumber'
                },
                {
                    title: l('Supplier'),
                    data: 'supplierTitle'
                },
                {
                    title: l('TotalAmount'),
                    data: null,
                    render: function (data, type, row) {
                        return row.currency + ' ' + Number(row.totalNetAmount + row.totalTaxAmount).toFixed(2);
                    }
                },
                {
                    title: l('Actions'),
                    orderable: false,
                    data: null,
                    defaultContent: '',
                    render: function (data, type, row) {
                        return '<button type="button" class="btn btn-primary btn-sm action-view" data-id="' + row.id + '" title="' + l('GoodsReceiptDetail') + '"><i class="fa fa-eye"></i></button>';
                    }
                }
            ]
        })
    );

    document.getElementById('GoodsReceiptsFilterFromDate').addEventListener('change', function () { dataTable.ajax.reload(); });
    document.getElementById('GoodsReceiptsFilterToDate').addEventListener('change', function () { dataTable.ajax.reload(); });

    document.getElementById('GoodsReceiptsFilterClearButton').addEventListener('click', function () {
        $('#GoodsReceiptsFilterFromDate').datepicker('clearDates');
        $('#GoodsReceiptsFilterToDate').datepicker('clearDates');
        dataTable.ajax.reload();
    });

    var goodsReceiptDetailModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('goodsReceiptDetailModal'));

    $('#goodsReceiptsTable tbody').on('click', '.action-view', function () {
        var id = $(this).data('id');

        goodsReceiptApi.get(id).then(function (goodsReceipt) {
            document.getElementById('GoodsReceiptDetail_DocumentNumber').textContent = goodsReceipt.documentNumber;
            document.getElementById('GoodsReceiptDetail_ReceiptDate').textContent = goodsReceipt.receiptDate.substring(0, 10);
            document.getElementById('GoodsReceiptDetail_OrderNumber').textContent = goodsReceipt.purchaseOrderNumber;
            document.getElementById('GoodsReceiptDetail_Supplier').textContent = goodsReceipt.supplierTitle;
            document.getElementById('GoodsReceiptDetail_Notes').textContent = goodsReceipt.notes || '-';

            var html = '';
            (goodsReceipt.lines || []).forEach(function (line) {
                html += '<tr' + (line.isOverReceipt ? ' class="table-warning"' : '') + '>' +
                    '<td>' + line.ingredientName + ' (' + line.ingredientCode + ')</td>' +
                    '<td>' + Number(line.quantity) + ' ' + line.purchaseUnitCode + '</td>' +
                    '<td>' + goodsReceipt.currency + ' ' + Number(line.unitPrice).toFixed(4) + '</td>' +
                    '<td>%' + line.taxRate + '</td>' +
                    '<td>' + goodsReceipt.currency + ' ' + Number(line.lineNetAmount + line.lineTaxAmount).toFixed(2) + '</td>' +
                    '</tr>';
            });
            document.getElementById('GoodsReceiptDetail_LinesBody').innerHTML = html;

            goodsReceiptDetailModal.show();
        });
    });
})();
