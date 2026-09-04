(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var purchaseOrderApi = restaurant.inventory.controllers.purchaseOrder;
    var goodsReceiptApi = restaurant.inventory.controllers.goodsReceipt;

    var purchaseOrderId = document.getElementById('PurchaseOrderId').value;

    document.getElementById('backToOrderButton').href = abp.appPath + 'PurchaseOrders/Detail?id=' + purchaseOrderId;

    // ABP'nin global datepicker enhancer'ı $(document).ready içinde çalışır - garanti altına
    // almak için burada da açıkça başlatılıyor (bkz. PurchaseOrders/Detail.js'teki aynı gerekçe).
    abp.dom.initializers.initializeDatepickers($('#GoodsReceipt_ReceiptDate'));

    function getIsoDateValue(inputId) {
        var date = $('#' + inputId).datepicker('getDate');
        if (!date) return null;
        var year = date.getFullYear();
        var month = String(date.getMonth() + 1).padStart(2, '0');
        var day = String(date.getDate()).padStart(2, '0');
        return year + '-' + month + '-' + day;
    }

    if (!$('#GoodsReceipt_ReceiptDate').datepicker('getDate')) {
        $('#GoodsReceipt_ReceiptDate').datepicker('setDate', new Date());
    }

    var currentOrder = null;

    function renderLines(order) {
        var lines = order.lines || [];
        var html = '';

        lines.forEach(function (line) {
            var remaining = line.quantity - (line.receivedQuantity || 0);
            var defaultQty = remaining > 0 ? remaining : 0;

            html += '<tr data-line-id="' + line.id + '">' +
                '<td>' + line.ingredientName + ' (' + line.ingredientCode + ')</td>' +
                '<td>' + Number(line.quantity) + ' ' + line.purchaseUnitCode + '</td>' +
                '<td>' + Number(line.receivedQuantity || 0) + ' ' + line.purchaseUnitCode + '</td>' +
                '<td' + (remaining < 0 ? ' class="text-danger"' : '') + '>' + Number(remaining) + ' ' + line.purchaseUnitCode + '</td>' +
                '<td><input type="number" step="0.0001" min="0" class="form-control form-control-sm line-receive-qty" value="' + defaultQty + '" /></td>' +
                '<td><input type="number" step="0.0001" min="0" class="form-control form-control-sm line-unit-price" value="' + line.unitPrice + '" /></td>' +
                '<td><input type="number" step="0.01" min="0" max="100" class="form-control form-control-sm line-tax-rate" value="' + line.taxRate + '" /></td>' +
                '<td><input type="text" class="form-control form-control-sm line-batch-number" /></td>' +
                '<td><input type="date" class="form-control form-control-sm line-expiration-date" /></td>' +
                '</tr>';
        });

        document.getElementById('goodsReceiptLinesTableBody').innerHTML = html;
    }

    function loadOrder() {
        return purchaseOrderApi.get(purchaseOrderId).then(function (order) {
            currentOrder = order;

            document.getElementById('GoodsReceiptOrderSummary').textContent =
                order.orderNumber + ' - ' + order.supplierTitle;

            var notReceivableMessage = document.getElementById('NotReceivableMessage');
            var submitButton = document.getElementById('submitGoodsReceiptButton');

            // PurchaseOrderStatus: Sent = 4
            if (order.status !== 4) {
                notReceivableMessage.textContent = l('Inventory:PurchaseOrderNotInReceivableStatus');
                notReceivableMessage.classList.remove('d-none');
                submitButton.disabled = true;
                document.getElementById('goodsReceiptLinesTableBody').innerHTML = '';
                return;
            }

            renderLines(order);
        });
    }

    document.getElementById('createGoodsReceiptForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var lines = [];
        $('#goodsReceiptLinesTableBody tr').each(function () {
            var $row = $(this);
            var quantity = parseFloat($row.find('.line-receive-qty').val()) || 0;

            if (quantity <= 0) {
                return;
            }

            var batchNumber = $row.find('.line-batch-number').val();
            var expirationDate = $row.find('.line-expiration-date').val();

            lines.push({
                purchaseOrderLineId: parseInt($row.data('line-id'), 10),
                quantity: quantity,
                unitPrice: parseFloat($row.find('.line-unit-price').val()) || 0,
                taxRate: parseFloat($row.find('.line-tax-rate').val()) || 0,
                batchNumber: batchNumber ? batchNumber : null,
                expirationDate: expirationDate ? expirationDate : null
            });
        });

        if (lines.length === 0) {
            abp.message.warn(l('NoReceivableLinesFound'));
            return;
        }

        abp.message.confirm(l('AreYouSureToCreateGoodsReceipt')).then(function (confirmed) {
            if (!confirmed) {
                return;
            }

            var dto = {
                purchaseOrderId: purchaseOrderId,
                receiptDate: getIsoDateValue('GoodsReceipt_ReceiptDate'),
                documentNumber: document.getElementById('GoodsReceipt_DocumentNumber').value,
                notes: document.getElementById('GoodsReceipt_Notes').value,
                lines: lines
            };

            goodsReceiptApi.create(dto).then(function (goodsReceipt) {
                var afterRedirect = function () {
                    window.location.href = abp.appPath + 'PurchaseOrders/Detail?id=' + purchaseOrderId;
                };

                if (goodsReceipt.warnings && goodsReceipt.warnings.length > 0) {
                    abp.message.warn(goodsReceipt.warnings.join('<br/>')).then(afterRedirect);
                } else {
                    afterRedirect();
                }
            });
        });
    });

    loadOrder();
})();
