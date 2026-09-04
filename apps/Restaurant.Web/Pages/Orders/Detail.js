(function () {
    'use strict';

    var l = abp.localization.getResource('Order');

    var orderApi = restaurant.order.controllers.order;
    var productApi = restaurant.products.controllers.product;
    // bkz. REST-183 - l() Order kaynağından okur, modifier grup/opsiyon adları ise ürün verisinden geliyor (lokalize edilmez).
    var lProduct = abp.localization.getResource('Product');

    var canAddLine = abp.auth.isGranted('Order.Orders.AddLine');
    var canRemoveLine = abp.auth.isGranted('Order.Orders.RemoveLine');
    var canCancel = abp.auth.isGranted('Order.Orders.Cancel');
    var canFireToKitchen = abp.auth.isGranted('Order.Orders.FireToKitchen');
    var canMarkReady = abp.auth.isGranted('Order.Orders.MarkReady');
    var canMarkDelivered = abp.auth.isGranted('Order.Orders.MarkDelivered');
    var canDeliverDirectly = abp.auth.isGranted('Order.Orders.DeliverDirectly');
    var canVoid = abp.auth.isGranted('Order.Orders.Void');
    var canComp = abp.auth.isGranted('Order.Orders.Comp');
    var canWaste = abp.auth.isGranted('Order.Orders.Waste');
    var canClose = abp.auth.isGranted('Order.Orders.Close');
    var canTakePayment = abp.auth.isGranted('Order.Orders.TakePayment');

    var orderId = document.getElementById('OrderId').value;

    // OrderStatus: Open=1, Closed=2, Cancelled=3 (bkz. REST-98 - sadeleşmiş 3 değerli enum)
    var statusLabels = {
        1: l('StatusOpen'),
        2: l('StatusClosed'),
        3: l('StatusCancelled')
    };

    var statusBadgeClasses = {
        1: 'bg-secondary',
        2: 'bg-success',
        3: 'bg-danger'
    };

    // OrderLineStatus: New=1, InKitchen=2, Ready=3, Delivered=4, Voided=5, Comp=6, Waste=7
    var lineStatusLabels = {
        1: l('OrderLineStatusNew'),
        2: l('OrderLineStatusInKitchen'),
        3: l('OrderLineStatusReady'),
        4: l('OrderLineStatusDelivered'),
        5: l('OrderLineStatusVoided'),
        6: l('OrderLineStatusComp'),
        7: l('OrderLineStatusWaste')
    };

    var lineStatusBadgeClasses = {
        1: 'bg-secondary',
        2: 'bg-warning',
        3: 'bg-info',
        4: 'bg-success',
        5: 'bg-dark',
        6: 'bg-primary',
        7: 'bg-danger'
    };

    var TERMINAL_LINE_STATUSES = [4, 5, 6, 7]; // Teslim/İptal/İkram/Zayi

    var serviceTypeLabels = {
        1: l('ServiceTypeDineIn'),
        2: l('ServiceTypeTakeaway'),
        3: l('ServiceTypePickUp')
    };

    var salesChannelLabels = {
        1: l('SalesChannelInStore'),
        2: l('SalesChannelPhone'),
        3: l('SalesChannelOnlinePlatform')
    };

    // ProductStockMode: Recipe=0, DirectStockLink=1, None=2 (bkz. REST-200) - Recipe DIŞINDAKİLER
    // mutfağı atlayıp doğrudan Teslim'e geçebilir (bkz. REST-201 "kolayı mutfağa gönderemem").
    var PRODUCT_STOCK_MODE_RECIPE = 0;

    var productNameById = {};
    var productStockModeById = {};
    var currentOrder = null;

    function isOrderOpen(order) {
        return order.status === 1;
    }

    function calculateAmountPaid(order) {
        return (order.payments || []).reduce(function (sum, p) { return sum + p.amount; }, 0);
    }

    function isReadyToClose(order) {
        if (!isOrderOpen(order) || order.lines.length === 0) {
            return false;
        }

        var allLinesTerminal = order.lines.every(function (line) {
            return TERMINAL_LINE_STATUSES.indexOf(line.status) !== -1;
        });

        return allLinesTerminal && calculateAmountPaid(order) >= order.totalAmount;
    }

    function getErrorCode(error) {
        return error && error.code;
    }

    // --- Rendering ---

    function renderHeader(order) {
        document.getElementById('OrderHeaderNumber').textContent = order.orderNumber;
        document.getElementById('OrderStatusBadge').innerHTML =
            '<span class="badge ' + (statusBadgeClasses[order.status] || 'bg-secondary') + '">' +
            (statusLabels[order.status] || order.status) + '</span>';
        document.getElementById('OrderServiceType').textContent = serviceTypeLabels[order.serviceType] || order.serviceType;
        document.getElementById('OrderSalesChannel').textContent = salesChannelLabels[order.salesChannel] || order.salesChannel;
        document.getElementById('OrderTotalAmount').textContent = Number(order.totalAmount).toFixed(2);
        document.getElementById('OrderTotalTaxAmount').textContent = Number(order.totalTaxAmount).toFixed(2);

        var amountPaid = calculateAmountPaid(order);
        document.getElementById('OrderAmountPaid').textContent = amountPaid.toFixed(2);
        document.getElementById('OrderRemainingBalance').textContent = (order.totalAmount - amountPaid).toFixed(2);

        var open = isOrderOpen(order);

        document.getElementById('addLineButton').classList.toggle('d-none', !(canAddLine && open));
        document.getElementById('cancelOrderButton').classList.toggle('d-none', !(canCancel && open));
        document.getElementById('takePaymentButton').classList.toggle('d-none', !(canTakePayment && open));

        var closeButton = document.getElementById('closeOrderButton');
        closeButton.classList.toggle('d-none', !(canClose && open));
        closeButton.disabled = !isReadyToClose(order);

        var fireButton = document.getElementById('fireSelectedButton');
        fireButton.classList.toggle('d-none', !(canFireToKitchen && open));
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

    function buildLineActionsHtml(order, line) {
        if (!isOrderOpen(order)) {
            return '';
        }

        var buttons = [];

        if (line.status === 1) { // New
            // bkz. REST-200/201: mutfak gerektirmeyen (StockMode≠Recipe, ör. kola) ürünler
            // InKitchen/Ready adımlarını atlayıp doğrudan Teslim'e geçebilir.
            var stockMode = productStockModeById[line.productVariantId];
            if (canDeliverDirectly && stockMode !== undefined && stockMode !== PRODUCT_STOCK_MODE_RECIPE) {
                buttons.push('<button type="button" class="btn btn-success btn-sm action-deliver-directly" data-line-id="' + line.id + '" title="' + l('DeliverDirectly') + '"><i class="fa fa-truck"></i></button>');
            }
            if (canVoid) {
                buttons.push('<button type="button" class="btn btn-outline-dark btn-sm action-void-line" data-line-id="' + line.id + '" title="' + l('VoidLine') + '"><i class="fa fa-ban"></i></button>');
            }
            if (canRemoveLine) {
                buttons.push('<button type="button" class="btn btn-danger btn-sm action-remove-line" data-line-id="' + line.id + '" title="' + l('RemoveLine') + '"><i class="fa fa-trash"></i></button>');
            }
        } else if (line.status === 2) { // InKitchen
            if (canMarkReady) {
                buttons.push('<button type="button" class="btn btn-info btn-sm action-mark-ready" data-line-id="' + line.id + '" title="' + l('MarkReady') + '"><i class="fa fa-check"></i></button>');
            }
        } else if (line.status === 3) { // Ready
            if (canMarkDelivered) {
                buttons.push('<button type="button" class="btn btn-success btn-sm action-mark-delivered" data-line-id="' + line.id + '" title="' + l('MarkDelivered') + '"><i class="fa fa-truck"></i></button>');
            }
        }

        if (line.status === 2 || line.status === 3 || line.status === 4) { // InKitchen/Ready/Delivered
            if (canComp) {
                buttons.push('<button type="button" class="btn btn-outline-primary btn-sm action-comp-line" data-line-id="' + line.id + '" title="' + l('Comp') + '"><i class="fa fa-gift"></i></button>');
            }
            if (canWaste) {
                buttons.push('<button type="button" class="btn btn-outline-danger btn-sm action-waste-line" data-line-id="' + line.id + '" title="' + l('Waste') + '"><i class="fa fa-exclamation-triangle"></i></button>');
            }
        }

        return buttons.join(' ');
    }

    function renderLines(order) {
        var tbody = document.getElementById('linesTableBody');
        tbody.innerHTML = '';

        var noLinesMessage = document.getElementById('NoLinesMessage');
        noLinesMessage.classList.toggle('d-none', order.lines.length > 0);

        var open = isOrderOpen(order);

        order.lines.forEach(function (line) {
            var tr = document.createElement('tr');

            var productName = productNameById[line.productVariantId] || line.productVariantId;

            if (line.selectedModifiers && line.selectedModifiers.length > 0) {
                var modifierNames = line.selectedModifiers.map(function (m) { return m.name; }).join(', ');
                productName += '<br><small class="text-muted">' + modifierNames + '</small>';
            }

            var checkboxHtml = '';
            if (open && canFireToKitchen && line.status === 1) {
                checkboxHtml = '<input type="checkbox" class="form-check-input line-select-checkbox" data-line-id="' + line.id + '" />';
            }

            var statusHtml = '<span class="badge ' + (lineStatusBadgeClasses[line.status] || 'bg-secondary') + '">' +
                (lineStatusLabels[line.status] || line.status) + '</span>';

            if (line.status === 7 && line.wasteReason) { // Waste
                statusHtml += ' <i class="fa fa-info-circle text-muted" title="' + (line.wasteReasonNote || '') + '"></i>';
            }

            tr.innerHTML =
                '<td>' + checkboxHtml + '</td>' +
                '<td>' + productName + '</td>' +
                '<td>' + line.quantity + '</td>' +
                '<td>' + Number(line.unitPrice).toFixed(2) + '</td>' +
                '<td>' + Number(line.lineTotal).toFixed(2) + '</td>' +
                '<td>' + Number(line.taxAmount).toFixed(2) + '</td>' +
                '<td>' + statusHtml + '</td>' +
                '<td>' + buildLineActionsHtml(order, line) + '</td>';

            tbody.appendChild(tr);
        });

        updateFireButtonState();
    }

    var paymentTypeLabels = {
        1: l('PaymentTypeCash'),
        2: l('PaymentTypeCard'),
        3: l('PaymentTypeMealCard'),
        4: l('PaymentTypeOther')
    };

    function renderPayments(order) {
        var tbody = document.getElementById('paymentsTableBody');
        tbody.innerHTML = '';

        var payments = order.payments || [];
        document.getElementById('NoPaymentsMessage').classList.toggle('d-none', payments.length > 0);

        payments.forEach(function (payment) {
            var tr = document.createElement('tr');
            tr.innerHTML =
                '<td>' + (paymentTypeLabels[payment.type] || payment.type) + '</td>' +
                '<td>' + Number(payment.amount).toFixed(2) + '</td>' +
                '<td>' + Number(payment.tip).toFixed(2) + '</td>' +
                '<td>' + new Date(payment.paidAt).toLocaleString() + '</td>';
            tbody.appendChild(tr);
        });
    }

    function resolveProductNamesAsync(order) {
        var missingIds = order.lines
            .map(function (l) { return l.productVariantId; })
            .filter(function (id) { return !(id in productNameById); });

        if (missingIds.length === 0) {
            return Promise.resolve();
        }

        return productApi.getLookup().then(function (products) {
            products.forEach(function (p) {
                productNameById[p.id] = p.name;
                productStockModeById[p.id] = p.stockMode;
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
                renderPayments(order);
            });
        });
    }

    loadOrderAsync();

    // --- Bulk fire to kitchen ---

    function updateFireButtonState() {
        var anyChecked = document.querySelectorAll('.line-select-checkbox:checked').length > 0;
        document.getElementById('fireSelectedButton').disabled = !anyChecked;
    }

    document.getElementById('linesTableBody').addEventListener('change', function (e) {
        if (e.target.classList.contains('line-select-checkbox')) {
            updateFireButtonState();
        }
    });

    document.getElementById('fireSelectedButton').addEventListener('click', function () {
        var lineIds = Array.prototype.map.call(
            document.querySelectorAll('.line-select-checkbox:checked'),
            function (cb) { return parseInt(cb.getAttribute('data-line-id'), 10); }
        );

        if (lineIds.length === 0) {
            return;
        }

        abp.message.confirm(l('AreYouSureToFireLines')).then(function (confirmed) {
            if (!confirmed) return;

            orderApi.fireLines(orderId, { lineIds: lineIds }).then(function () {
                abp.notify.success(l('SuccessfullyFired'));
                loadOrderAsync();
            });
        });
    });

    // --- Per-line actions ---

    document.getElementById('linesTableBody').addEventListener('click', function (e) {
        var removeButton = e.target.closest('.action-remove-line');
        if (removeButton) {
            var removeLineId = removeButton.getAttribute('data-line-id');
            abp.message.confirm(l('AreYouSureToDelete')).then(function (confirmed) {
                if (confirmed) {
                    orderApi.removeLine(orderId, removeLineId).then(function () {
                        abp.notify.success(l('SuccessfullyDeleted'));
                        loadOrderAsync();
                    });
                }
            });
            return;
        }

        var deliverDirectlyButton = e.target.closest('.action-deliver-directly');
        if (deliverDirectlyButton) {
            var deliverDirectlyLineId = parseInt(deliverDirectlyButton.getAttribute('data-line-id'), 10);
            orderApi.deliverLinesDirectly(orderId, { lineIds: [deliverDirectlyLineId] }).then(function () {
                abp.notify.success(l('SuccessfullyUpdated'));
                loadOrderAsync();
            });
            return;
        }

        var voidButton = e.target.closest('.action-void-line');
        if (voidButton) {
            var voidLineId = voidButton.getAttribute('data-line-id');
            abp.message.confirm(l('AreYouSureToDelete')).then(function (confirmed) {
                if (confirmed) {
                    orderApi.voidLine(orderId, voidLineId).then(function () {
                        abp.notify.success(l('SuccessfullyUpdated'));
                        loadOrderAsync();
                    });
                }
            });
            return;
        }

        var readyButton = e.target.closest('.action-mark-ready');
        if (readyButton) {
            var readyLineId = parseInt(readyButton.getAttribute('data-line-id'), 10);
            orderApi.markLinesReady(orderId, { lineIds: [readyLineId] }).then(function () {
                abp.notify.success(l('SuccessfullyUpdated'));
                loadOrderAsync();
            });
            return;
        }

        var deliveredButton = e.target.closest('.action-mark-delivered');
        if (deliveredButton) {
            var deliveredLineId = parseInt(deliveredButton.getAttribute('data-line-id'), 10);
            orderApi.markLinesDelivered(orderId, { lineIds: [deliveredLineId] }).then(function () {
                abp.notify.success(l('SuccessfullyUpdated'));
                loadOrderAsync();
            });
            return;
        }

        var compButton = e.target.closest('.action-comp-line');
        if (compButton) {
            var compLineId = compButton.getAttribute('data-line-id');
            abp.message.confirm(l('AreYouSureToDelete')).then(function (confirmed) {
                if (confirmed) {
                    orderApi.compLine(orderId, compLineId).then(function () {
                        abp.notify.success(l('SuccessfullyUpdated'));
                        loadOrderAsync();
                    });
                }
            });
            return;
        }

        var wasteButton = e.target.closest('.action-waste-line');
        if (wasteButton) {
            openWasteReasonModal({ type: 'line', lineId: wasteButton.getAttribute('data-line-id') });
        }
    });

    // --- Waste reason modal (satır zayi + gerekirse sipariş iptali için ortak) ---

    var wasteReasonModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('wasteReasonModal'));
    var wasteReasonSelect = document.getElementById('WasteReason_Reason');
    var wasteReasonNoteInput = document.getElementById('WasteReason_Note');
    var pendingWasteAction = null;

    function openWasteReasonModal(action) {
        pendingWasteAction = action;
        document.getElementById('wasteReasonForm').reset();
        wasteReasonModal.show();
    }

    document.getElementById('wasteReasonForm').addEventListener('submit', function (e) {
        e.preventDefault();

        if (!pendingWasteAction) {
            return;
        }

        var reason = parseInt(wasteReasonSelect.value, 10);
        var note = wasteReasonNoteInput.value || null;

        if (pendingWasteAction.type === 'line') {
            orderApi.wasteLine(orderId, pendingWasteAction.lineId, { reason: reason, note: note }).then(function () {
                wasteReasonModal.hide();
                abp.notify.success(l('SuccessfullyUpdated'));
                loadOrderAsync();
            });
        } else if (pendingWasteAction.type === 'cancel') {
            cancelOrderAsync(reason, note).then(function () {
                wasteReasonModal.hide();
            });
        }
    });

    // --- Cancel order (fired satır varsa zayi nedeni ister) ---

    function cancelOrderAsync(wasteReason, wasteReasonNote) {
        return orderApi.cancel(
            orderId,
            { wasteReason: wasteReason, wasteReasonNote: wasteReasonNote },
            { abpHandleError: false }
        ).then(function () {
            abp.notify.success(l('SuccessfullyCancelled'));
            loadOrderAsync();
        }, function (error) {
            if (getErrorCode(error) === 'Order:WasteReasonRequired') {
                openWasteReasonModal({ type: 'cancel' });
            } else {
                abp.message.error((error && error.message) || l('SuccessfullyUpdated'));
            }
        });
    }

    document.getElementById('cancelOrderButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToCancelOrder')).then(function (confirmed) {
            if (confirmed) {
                cancelOrderAsync(null, null);
            }
        });
    });

    // --- Close order ---

    document.getElementById('closeOrderButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToCloseOrder')).then(function (confirmed) {
            if (confirmed) {
                orderApi.close(orderId).then(function () {
                    abp.notify.success(l('SuccessfullyClosed'));
                    loadOrderAsync();
                });
            }
        });
    });

    // --- Add line modal ---

    var addLineModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('addLineModal'));
    var productSelect = document.getElementById('NewLine_ProductId');
    var modifierGroupsContainer = document.getElementById('NewLine_ModifierGroups');
    var availableProducts = [];

    document.getElementById('addLineButton').addEventListener('click', function () {
        document.getElementById('addLineForm').reset();
        modifierGroupsContainer.innerHTML = '';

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

    // bkz. REST-183/REST-183b - ürün seçilince o ürüne atanmış modifier gruplarını, BU ŞUBEDE satışa
    // açık opsiyonları ve şubeye özel fiyatlarını sunucudan çözümlenmiş halde çeker/render eder.
    productSelect.addEventListener('change', function () {
        modifierGroupsContainer.innerHTML = '';

        var selected = availableProducts.find(function (p) { return p.id === productSelect.value; });
        if (!selected) {
            return;
        }

        productApi.getModifierGroupsForBranch(selected.productId, currentOrder.organizationUnitId).then(function (groups) {
            var applicableGroups = groups.filter(function (g) { return g.options.length > 0; });
            renderModifierGroups(applicableGroups);
        });
    });

    function renderModifierGroups(groups) {
        modifierGroupsContainer.innerHTML = groups.map(function (group) {
            var inputType = group.selectionType === 1 ? 'radio' : 'checkbox';
            var inputName = 'modifierGroup_' + group.id;

            var optionsHtml = group.options.map(function (option) {
                var extraChargeText = option.extraCharge > 0 ? ' (+' + Number(option.extraCharge).toFixed(2) + ')' : '';
                return '<div class="form-check">' +
                    '<input class="form-check-input modifier-option-input" type="' + inputType + '" name="' + inputName + '" value="' + option.id + '" id="ModifierOption_' + option.id + '" />' +
                    '<label class="form-check-label" for="ModifierOption_' + option.id + '">' + option.name + extraChargeText + '</label>' +
                    '</div>';
            }).join('');

            var noneOptionHtml = (!group.isRequired && inputType === 'radio')
                ? '<div class="form-check">' +
                    '<input class="form-check-input" type="radio" name="' + inputName + '" value="" id="ModifierOption_None_' + group.id + '" checked />' +
                    '<label class="form-check-label text-muted" for="ModifierOption_None_' + group.id + '">' + l('NoModifiersSelected') + '</label>' +
                    '</div>'
                : '';

            var requiredBadge = group.isRequired ? ' <span class="badge bg-danger">' + lProduct('Required') + '</span>' : '';

            return '<div class="mb-3">' +
                '<label class="form-label">' + group.name + requiredBadge + '</label>' +
                '<div class="border rounded p-2">' + noneOptionHtml + optionsHtml + '</div>' +
                '</div>';
        }).join('');
    }

    function collectSelectedModifierOptionIds() {
        return Array.prototype.map.call(
            modifierGroupsContainer.querySelectorAll('.modifier-option-input:checked'),
            function (input) { return input.value; }
        );
    }

    document.getElementById('addLineForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var input = {
            productVariantId: productSelect.value,
            quantity: parseFloat(document.getElementById('NewLine_Quantity').value),
            selectedModifierOptionIds: collectSelectedModifierOptionIds()
        };

        orderApi.addLine(orderId, input).then(function () {
            addLineModal.hide();
            loadOrderAsync();
        });
    });

    // --- Add payment modal ---

    var addPaymentModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('addPaymentModal'));

    document.getElementById('takePaymentButton').addEventListener('click', function () {
        document.getElementById('addPaymentForm').reset();
    });

    document.getElementById('addPaymentForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var input = {
            paymentType: parseInt(document.getElementById('NewPayment_Type').value, 10),
            amount: parseFloat(document.getElementById('NewPayment_Amount').value),
            tip: parseFloat(document.getElementById('NewPayment_Tip').value || '0')
        };

        orderApi.addPayment(orderId, input).then(function () {
            addPaymentModal.hide();
            abp.notify.success(l('SuccessfullyPaid'));
            loadOrderAsync();
        });
    });
})();
