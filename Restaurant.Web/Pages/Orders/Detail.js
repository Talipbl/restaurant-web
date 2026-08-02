(function () {
    'use strict';

    var l = abp.localization.getResource('Order');

    var orderApi = restaurant.order.controllers.order;
    var productApi = restaurant.products.controllers.product;

    var canAddLine = abp.auth.isGranted('Order.Orders.AddLine');
    var canRemoveLine = abp.auth.isGranted('Order.Orders.RemoveLine');
    var canCancel = abp.auth.isGranted('Order.Orders.Cancel');

    var orderId = document.getElementById('OrderId').value;

    var statusLabels = {
        1: l('StatusOpen'),
        2: l('StatusPreparing'),
        3: l('StatusDelivered'),
        4: l('StatusClosed'),
        5: l('StatusCancelled')
    };

    var statusBadgeClasses = {
        1: 'bg-secondary',
        2: 'bg-warning',
        3: 'bg-info',
        4: 'bg-success',
        5: 'bg-danger'
    };

    var serviceTypeLabels = {
        1: l('ServiceTypeDineIn'),
        2: l('ServiceTypeTakeaway'),
        3: l('ServiceTypePickUp')
    };

    var productNameById = {};
    var currentOrder = null;

    function isModifiable(order) {
        return order.status !== 4 && order.status !== 5; // Closed / Cancelled değilse
    }

    function renderHeader(order) {
        document.getElementById('OrderHeaderNumber').textContent = order.orderNumber;
        document.getElementById('OrderStatusBadge').innerHTML =
            '<span class="badge ' + (statusBadgeClasses[order.status] || 'bg-secondary') + '">' +
            (statusLabels[order.status] || order.status) + '</span>';
        document.getElementById('OrderServiceType').textContent = serviceTypeLabels[order.serviceType] || order.serviceType;
        document.getElementById('OrderTotalAmount').textContent = Number(order.totalAmount).toFixed(2);

        var addLineButton = document.getElementById('addLineButton');
        var cancelButton = document.getElementById('cancelOrderButton');
        var modifiable = isModifiable(order);

        addLineButton.classList.toggle('d-none', !(canAddLine && modifiable));
        cancelButton.classList.toggle('d-none', !(canCancel && modifiable));
    }

    function renderTableInfo(order) {
        if (order.serviceType !== 1 || !order.tableId) {
            document.getElementById('OrderTable').textContent = '-';
            return;
        }

        restaurant.order.controllers.table.get(order.tableId).then(function (table) {
            document.getElementById('OrderTable').textContent = table.number;
        });
    }

    function renderLines(order) {
        var tbody = document.getElementById('linesTableBody');
        tbody.innerHTML = '';

        var noLinesMessage = document.getElementById('NoLinesMessage');
        noLinesMessage.classList.toggle('d-none', order.lines.length > 0);

        var modifiable = isModifiable(order);

        order.lines.forEach(function (line) {
            var tr = document.createElement('tr');

            var productName = productNameById[line.productId] || line.productId;

            var actionsHtml = '';
            if (canRemoveLine && modifiable) {
                actionsHtml = '<button type="button" class="btn btn-danger btn-sm action-remove-line" data-line-id="' + line.id + '" title="' + l('RemoveLine') + '"><i class="fa fa-trash"></i></button>';
            }

            tr.innerHTML =
                '<td>' + productName + '</td>' +
                '<td>' + line.quantity + '</td>' +
                '<td>' + Number(line.unitPrice).toFixed(2) + '</td>' +
                '<td>' + Number(line.lineTotal).toFixed(2) + '</td>' +
                '<td>' + actionsHtml + '</td>';

            tbody.appendChild(tr);
        });
    }

    function resolveProductNamesAsync(order) {
        var missingIds = order.lines
            .map(function (l) { return l.productId; })
            .filter(function (id) { return !(id in productNameById); });

        if (missingIds.length === 0) {
            return Promise.resolve();
        }

        return productApi.getLookup().then(function (products) {
            products.forEach(function (p) {
                productNameById[p.id] = p.name;
            });
        });
    }

    function loadOrderAsync() {
        return orderApi.get(orderId).then(function (order) {
            currentOrder = order;
            return resolveProductNamesAsync(order).then(function () {
                renderHeader(order);
                renderTableInfo(order);
                renderLines(order);
            });
        });
    }

    loadOrderAsync();

    // --- Remove line ---

    document.getElementById('linesTableBody').addEventListener('click', function (e) {
        var button = e.target.closest('.action-remove-line');
        if (!button) return;

        var lineId = button.getAttribute('data-line-id');

        abp.message.confirm(l('AreYouSureToDelete')).then(function (confirmed) {
            if (confirmed) {
                orderApi.removeLine(orderId, lineId).then(function () {
                    abp.notify.success(l('SuccessfullyDeleted'));
                    loadOrderAsync();
                });
            }
        });
    });

    // --- Cancel order ---

    document.getElementById('cancelOrderButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToCancelOrder')).then(function (confirmed) {
            if (confirmed) {
                orderApi.cancel(orderId).then(function () {
                    abp.notify.success(l('SuccessfullyCancelled'));
                    loadOrderAsync();
                });
            }
        });
    });

    // --- Add line modal ---

    var addLineModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('addLineModal'));
    var productSelect = document.getElementById('NewLine_ProductId');
    var unitPriceInput = document.getElementById('NewLine_UnitPrice');
    var availableProducts = [];

    document.getElementById('addLineButton').addEventListener('click', function () {
        document.getElementById('addLineForm').reset();

        productApi.getAvailableProducts(currentOrder.organizationUnitId, { maxResultCount: 1000, sorting: 'name' }).then(function (result) {
            availableProducts = result.items;
            productSelect.innerHTML = '<option value="">' + l('SelectProduct') + '</option>';
            availableProducts.forEach(function (p) {
                var option = document.createElement('option');
                option.value = p.id;
                option.text = p.name;
                productSelect.appendChild(option);
            });
        });
    });

    productSelect.addEventListener('change', function () {
        var selected = availableProducts.find(function (p) { return p.id === productSelect.value; });
        unitPriceInput.value = selected ? selected.price : '';
    });

    document.getElementById('addLineForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var input = {
            productId: productSelect.value,
            quantity: parseFloat(document.getElementById('NewLine_Quantity').value),
            unitPrice: parseFloat(unitPriceInput.value)
        };

        orderApi.addLine(orderId, input).then(function () {
            addLineModal.hide();
            loadOrderAsync();
        });
    });
})();
