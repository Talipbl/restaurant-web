(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var purchaseOrderApi = restaurant.inventory.controllers.purchaseOrder;
    var supplierIngredientApi = restaurant.inventory.controllers.supplierIngredient;

    var canUpdate = abp.auth.isGranted('Procurement.PurchaseOrders.Update');
    var canSubmitForApproval = abp.auth.isGranted('Procurement.PurchaseOrders.SubmitForApproval');
    var canApprove = abp.auth.isGranted('Procurement.PurchaseOrders.Approve');
    var canRevertToDraft = abp.auth.isGranted('Procurement.PurchaseOrders.RevertToDraft');
    var canMarkAsSent = abp.auth.isGranted('Procurement.PurchaseOrders.MarkAsSent');
    var canClose = abp.auth.isGranted('Procurement.PurchaseOrders.Close');
    var canCancel = abp.auth.isGranted('Procurement.PurchaseOrders.Cancel');
    var canCreateGoodsReceipt = abp.auth.isGranted('Procurement.GoodsReceipts.Create');

    var purchaseOrderId = document.getElementById('PurchaseOrderId').value;

    // PurchaseOrderStatus: Draft=1, PendingApproval=2, Approved=3, Sent=4, Closed=5, Cancelled=6
    var EDITABLE_STATUSES = [1, 2];

    var statusLabels = {
        1: l('PurchaseOrderStatus:1'),
        2: l('PurchaseOrderStatus:2'),
        3: l('PurchaseOrderStatus:3'),
        4: l('PurchaseOrderStatus:4'),
        5: l('PurchaseOrderStatus:5'),
        6: l('PurchaseOrderStatus:6')
    };

    var statusBadgeClasses = {
        1: 'bg-secondary',
        2: 'bg-warning',
        3: 'bg-info',
        4: 'bg-primary',
        5: 'bg-success',
        6: 'bg-danger'
    };

    // ABP'nin global datepicker enhancer'ı $(document).ready içinde çalışır - garanti altına
    // almak için burada da açıkça başlatılıyor (bkz. Suppliers/Index.js'teki aynı gerekçe).
    abp.dom.initializers.initializeDatepickers($('#EditHeader_OrderDate, #EditHeader_ExpectedDeliveryDate'));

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

    var ingredientDefinitionsById = {};
    var ingredientDefinitionsLoaded = restaurant.inventory.controllers.ingredient.getDefinitionLookup().then(function (definitions) {
        definitions.forEach(function (d) {
            ingredientDefinitionsById[d.id] = d;
        });
    });

    var currentOrder = null;

    function isEditable(order) {
        return EDITABLE_STATUSES.indexOf(order.status) !== -1;
    }

    function formatDate(value) {
        return value ? value.substring(0, 10) : '-';
    }

    // --- Rendering ---

    function renderHeader(order) {
        document.getElementById('PurchaseOrderHeaderNumber').textContent = order.orderNumber;
        document.getElementById('PurchaseOrderStatusBadge').innerHTML =
            '<span class="badge ' + (statusBadgeClasses[order.status] || 'bg-secondary') + '">' +
            (statusLabels[order.status] || order.status) + '</span>';
        document.getElementById('PurchaseOrderSupplier').textContent = order.supplierTitle;
        document.getElementById('PurchaseOrderDate').textContent = formatDate(order.orderDate);
        document.getElementById('PurchaseOrderExpectedDeliveryDate').textContent = formatDate(order.expectedDeliveryDate);
        document.getElementById('PurchaseOrderApprovedAt').textContent = order.approvedAt ? formatDate(order.approvedAt) : '-';
        document.getElementById('PurchaseOrderCurrency').textContent = order.currency;
        document.getElementById('PurchaseOrderNotes').textContent = order.notes || '-';

        document.getElementById('PurchaseOrderTotalNet').textContent = order.currency + ' ' + Number(order.totalNetAmount).toFixed(2);
        document.getElementById('PurchaseOrderTotalTax').textContent = order.currency + ' ' + Number(order.totalTaxAmount).toFixed(2);
        document.getElementById('PurchaseOrderTotalAmount').textContent = order.currency + ' ' + Number(order.totalNetAmount + order.totalTaxAmount).toFixed(2);

        var editable = isEditable(order);

        document.getElementById('editHeaderButton').classList.toggle('d-none', !(canUpdate && editable));
        document.getElementById('addLineButton').classList.toggle('d-none', !(canUpdate && editable));

        document.getElementById('submitForApprovalButton').classList.toggle('d-none', !(canSubmitForApproval && order.status === 1));
        document.getElementById('approveButton').classList.toggle('d-none', !(canApprove && order.status === 2));
        document.getElementById('revertToDraftButton').classList.toggle('d-none', !(canRevertToDraft && (order.status === 2 || order.status === 3)));
        document.getElementById('markAsSentButton').classList.toggle('d-none', !(canMarkAsSent && order.status === 3));
        document.getElementById('closePurchaseOrderButton').classList.toggle('d-none', !(canClose && order.status === 4));
        document.getElementById('cancelPurchaseOrderButton').classList.toggle('d-none', !(canCancel && order.status !== 5 && order.status !== 6));

        var createGoodsReceiptButton = document.getElementById('createGoodsReceiptButton');
        createGoodsReceiptButton.classList.toggle('d-none', !(canCreateGoodsReceipt && order.status === 4));
        createGoodsReceiptButton.href = abp.appPath + 'GoodsReceipts/Create?purchaseOrderId=' + purchaseOrderId;

        document.getElementById('goodsReceiptHistoryButton').href = abp.appPath + 'GoodsReceipts?purchaseOrderId=' + purchaseOrderId;
    }

    function renderLines(order) {
        var editable = isEditable(order);
        var lines = order.lines || [];

        if (lines.length === 0) {
            document.getElementById('linesTableBody').innerHTML = '';
            document.getElementById('NoLinesMessage').classList.remove('d-none');
            return;
        }

        document.getElementById('NoLinesMessage').classList.add('d-none');

        var html = '';
        lines.forEach(function (line) {
            html += '<tr>' +
                '<td>' + line.ingredientName + ' (' + line.ingredientCode + ')</td>' +
                '<td>' + Number(line.quantity) + ' ' + line.purchaseUnitCode + '</td>' +
                '<td>' + line.purchaseUnitCode + '</td>' +
                '<td>' + order.currency + ' ' + Number(line.unitPrice).toFixed(4) + '</td>' +
                '<td>%' + line.taxRate + '</td>' +
                '<td>' + order.currency + ' ' + Number(line.lineNetAmount).toFixed(2) + '</td>' +
                '<td>' + order.currency + ' ' + Number(line.lineTaxAmount).toFixed(2) + '</td>' +
                '<td>' + order.currency + ' ' + Number(line.lineNetAmount + line.lineTaxAmount).toFixed(2) + '</td>' +
                '<td>' + Number(line.receivedQuantity || 0) + ' ' + line.purchaseUnitCode + '</td>' +
                '<td' + (line.remainingQuantity < 0 ? ' class="text-danger"' : '') + '>' + Number(line.remainingQuantity) + ' ' + line.purchaseUnitCode + '</td>' +
                '<td class="d-flex gap-1">' +
                (editable && canUpdate ? '<button type="button" class="btn btn-primary btn-sm action-edit-line" data-line-id="' + line.id + '"><i class="fa fa-edit"></i></button>' : '') +
                (editable && canUpdate ? '<button type="button" class="btn btn-danger btn-sm action-remove-line" data-line-id="' + line.id + '"><i class="fa fa-trash"></i></button>' : '') +
                '</td>' +
                '</tr>';
        });

        document.getElementById('linesTableBody').innerHTML = html;
    }

    function render(order) {
        currentOrder = order;
        renderHeader(order);
        renderLines(order);
    }

    function loadOrder() {
        return purchaseOrderApi.get(purchaseOrderId).then(render);
    }

    // --- Status actions ---

    function bindStatusAction(buttonId, action, confirmMessage) {
        document.getElementById(buttonId).addEventListener('click', function () {
            if (confirmMessage) {
                abp.message.confirm(confirmMessage).then(function (confirmed) {
                    if (confirmed) {
                        action(purchaseOrderId).then(render);
                    }
                });
            } else {
                action(purchaseOrderId).then(render);
            }
        });
    }

    bindStatusAction('submitForApprovalButton', purchaseOrderApi.submitForApproval);
    bindStatusAction('approveButton', purchaseOrderApi.approve);
    bindStatusAction('revertToDraftButton', purchaseOrderApi.revertToDraft);
    bindStatusAction('markAsSentButton', purchaseOrderApi.markAsSent);
    bindStatusAction('closePurchaseOrderButton', purchaseOrderApi.close);
    bindStatusAction('cancelPurchaseOrderButton', purchaseOrderApi.cancel, l('AreYouSureToCancelPurchaseOrder'));

    // --- Edit header modal ---

    var editHeaderModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('editHeaderModal'));

    document.getElementById('editHeaderButton').addEventListener('click', function () {
        setIsoDateValue('EditHeader_OrderDate', formatDate(currentOrder.orderDate) === '-' ? null : currentOrder.orderDate.substring(0, 10));
        setIsoDateValue('EditHeader_ExpectedDeliveryDate', currentOrder.expectedDeliveryDate ? currentOrder.expectedDeliveryDate.substring(0, 10) : null);
        document.getElementById('EditHeader_Currency').value = currentOrder.currency;
        document.getElementById('EditHeader_Notes').value = currentOrder.notes || '';
    });

    document.getElementById('editHeaderForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var dto = {
            orderDate: getIsoDateValue('EditHeader_OrderDate'),
            expectedDeliveryDate: getIsoDateValue('EditHeader_ExpectedDeliveryDate'),
            currency: document.getElementById('EditHeader_Currency').value,
            notes: document.getElementById('EditHeader_Notes').value
        };

        purchaseOrderApi.updateHeader(purchaseOrderId, dto).then(function (order) {
            editHeaderModal.hide();
            render(order);
        });
    });

    // --- Add/Edit line modal ---

    var lineModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('lineModal'));
    var ingredientSelect = document.getElementById('Line_IngredientDefinitionId');
    var purchaseUnitSelect = document.getElementById('Line_PurchaseUnitCode');

    function populatePurchaseUnitOptions(definitionId, selectedCode) {
        var definition = ingredientDefinitionsById[definitionId];
        var codes = definition ? definition.purchaseUnitCodes : [];

        purchaseUnitSelect.innerHTML = '<option value="">' + l('SelectPurchaseUnit') + '</option>' +
            codes.map(function (code) {
                return '<option value="' + code + '">' + code + '</option>';
            }).join('');

        if (selectedCode) {
            purchaseUnitSelect.value = selectedCode;
        }
    }

    function suggestPrice() {
        var definitionId = ingredientSelect.value;
        var warning = document.getElementById('Line_PriceSuggestionWarning');

        if (!definitionId || !currentOrder) {
            return;
        }

        supplierIngredientApi.getCurrentPrice(currentOrder.supplierId, definitionId).then(function (price) {
            if (price) {
                document.getElementById('Line_UnitPrice').value = price.unitPrice;
                document.getElementById('Line_TaxRate').value = price.taxRate;
                warning.classList.add('d-none');
            } else {
                warning.classList.remove('d-none');
            }
        });
    }

    ingredientSelect.addEventListener('change', function () {
        populatePurchaseUnitOptions(ingredientSelect.value);
        suggestPrice();
    });

    function resetLineForm() {
        document.getElementById('Line_EditingId').value = '';
        document.getElementById('LineModal_Title').textContent = l('AddLine');
        document.getElementById('lineForm').reset();
        ingredientSelect.disabled = false;
        purchaseUnitSelect.innerHTML = '<option value="">' + l('SelectPurchaseUnit') + '</option>';
        document.getElementById('Line_PriceSuggestionWarning').classList.add('d-none');
    }

    document.getElementById('addLineButton').addEventListener('click', function () {
        resetLineForm();
    });

    var linesTableBody = $('#linesTableBody');

    linesTableBody.on('click', '.action-edit-line', function () {
        var lineId = $(this).data('line-id');
        var line = (currentOrder.lines || []).find(function (l) { return l.id === lineId; });
        if (!line) return;

        resetLineForm();
        document.getElementById('Line_EditingId').value = line.id;
        document.getElementById('LineModal_Title').textContent = l('AddLine') + ' - ' + line.ingredientName;
        ingredientSelect.value = line.ingredientDefinitionId;
        ingredientSelect.disabled = true;
        populatePurchaseUnitOptions(line.ingredientDefinitionId, line.purchaseUnitCode);
        document.getElementById('Line_Quantity').value = line.quantity;
        document.getElementById('Line_UnitPrice').value = line.unitPrice;
        document.getElementById('Line_TaxRate').value = line.taxRate;

        lineModal.show();
    });

    linesTableBody.on('click', '.action-remove-line', function () {
        var lineId = $(this).data('line-id');

        abp.message.confirm(l('AreYouSureToDelete')).then(function (confirmed) {
            if (confirmed) {
                purchaseOrderApi.removeLine(purchaseOrderId, lineId).then(render);
            }
        });
    });

    document.getElementById('lineForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var editingId = document.getElementById('Line_EditingId').value;

        var dto = {
            ingredientDefinitionId: ingredientSelect.value,
            quantity: parseFloat(document.getElementById('Line_Quantity').value) || 0,
            purchaseUnitCode: purchaseUnitSelect.value,
            unitPrice: parseFloat(document.getElementById('Line_UnitPrice').value) || 0,
            taxRate: parseFloat(document.getElementById('Line_TaxRate').value) || 0
        };

        var request = editingId
            ? purchaseOrderApi.updateLine(purchaseOrderId, parseInt(editingId, 10), dto)
            : purchaseOrderApi.addLine(purchaseOrderId, dto);

        request.then(function (order) {
            lineModal.hide();
            render(order);
        });
    });

    ingredientDefinitionsLoaded.then(loadOrder);
})();
