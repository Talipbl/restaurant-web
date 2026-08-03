(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var purchaseOrderApi = restaurant.inventory.controllers.purchaseOrder;

    var canCreate = abp.auth.isGranted('Procurement.PurchaseOrders.Create');
    var canDelete = abp.auth.isGranted('Procurement.PurchaseOrders.Delete');

    // PurchaseOrderStatus: Draft=1, PendingApproval=2, Approved=3, Sent=4, Closed=5, Cancelled=6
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

    var newPurchaseOrderButton = document.getElementById('newPurchaseOrderButton');
    if (newPurchaseOrderButton && !canCreate) {
        newPurchaseOrderButton.style.display = 'none';
    }

    // ABP'nin global datepicker enhancer'ı $(document).ready içinde çalışır (bkz. Suppliers/Index.js
    // içindeki aynı gerekçe) - burada da açıkça başlatılıyor, birden fazla çağrı zararsız.
    abp.dom.initializers.initializeDatepickers($(
        '#PurchaseOrdersFilterFromDate, #PurchaseOrdersFilterToDate, ' +
        '#NewPurchaseOrder_OrderDate, #NewPurchaseOrder_ExpectedDeliveryDate'
    ));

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
        var filterText = document.getElementById('PurchaseOrdersFilterText').value;
        var status = document.getElementById('PurchaseOrdersFilterStatus').value;
        var supplierId = document.getElementById('PurchaseOrdersFilterSupplierId').value;
        var fromDate = getIsoDateValue('PurchaseOrdersFilterFromDate');
        var toDate = getIsoDateValue('PurchaseOrdersFilterToDate');

        if (filterText) result.filter = filterText;
        if (status) result.status = status;
        if (supplierId) result.supplierId = supplierId;
        if (fromDate) result.fromDate = fromDate;
        if (toDate) result.toDate = toDate;

        return result;
    }

    var dataTable = $('#purchaseOrdersTable').DataTable(
        abp.libs.datatables.normalizeConfiguration({
            serverSide: true,
            paging: true,
            order: [[0, 'desc']],
            searching: false,
            ajax: abp.libs.datatables.createAjax(purchaseOrderApi.getList, filterInputAction),
            columnDefs: [
                {
                    title: l('OrderNumber'),
                    data: 'orderNumber'
                },
                {
                    title: l('Supplier'),
                    data: 'supplierTitle'
                },
                {
                    title: l('OrderDate'),
                    data: 'orderDate',
                    render: function (data) {
                        return data ? data.substring(0, 10) : '';
                    }
                },
                {
                    title: l('Status'),
                    data: 'status',
                    render: function (data) {
                        return '<span class="badge ' + (statusBadgeClasses[data] || 'bg-secondary') + '">' +
                            (statusLabels[data] || data) + '</span>';
                    }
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
                        var html = '<div class="d-flex gap-1">';
                        html += '<a class="btn btn-primary btn-sm" href="' + abp.appPath + 'PurchaseOrders/Detail?id=' + row.id + '" title="' + l('PurchaseOrderDetail') + '"><i class="fa fa-eye"></i></a>';

                        if (canDelete && row.status === 1) {
                            html += '<button type="button" class="btn btn-danger btn-sm action-delete" title="' + l('Delete') + '"><i class="fa fa-trash"></i></button>';
                        }

                        html += '</div>';
                        return html;
                    }
                }
            ]
        })
    );

    var filterDebounceTimer = null;

    function reloadTableDebounced() {
        clearTimeout(filterDebounceTimer);
        filterDebounceTimer = setTimeout(function () {
            dataTable.ajax.reload();
        }, 400);
    }

    document.getElementById('PurchaseOrdersFilterText').addEventListener('input', reloadTableDebounced);

    ['PurchaseOrdersFilterStatus', 'PurchaseOrdersFilterSupplierId'].forEach(function (id) {
        document.getElementById(id).addEventListener('change', function () {
            dataTable.ajax.reload();
        });
    });

    $('#PurchaseOrdersFilterFromDate, #PurchaseOrdersFilterToDate').on('change changeDate', function () {
        dataTable.ajax.reload();
    });

    document.getElementById('PurchaseOrdersFilterClearButton').addEventListener('click', function () {
        document.getElementById('PurchaseOrdersFilterText').value = '';
        document.getElementById('PurchaseOrdersFilterStatus').value = '';
        document.getElementById('PurchaseOrdersFilterSupplierId').value = '';
        $('#PurchaseOrdersFilterFromDate').datepicker('clearDates');
        $('#PurchaseOrdersFilterToDate').datepicker('clearDates');
        dataTable.ajax.reload();
    });

    var purchaseOrdersTableBody = $('#purchaseOrdersTable tbody');

    purchaseOrdersTableBody.on('click', '.action-delete', function () {
        var record = dataTable.row($(this).closest('tr')).data();
        abp.message.confirm(l('AreYouSureToDelete')).then(function (confirmed) {
            if (confirmed) {
                purchaseOrderApi['delete'](record.id).then(function () {
                    abp.notify.success(l('SuccessfullyDeleted'));
                    dataTable.ajax.reload();
                });
            }
        });
    });

    // --- Create modal ---

    var createPurchaseOrderModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('createPurchaseOrderModal'));

    document.getElementById('createPurchaseOrderModal').addEventListener('show.bs.modal', function () {
        if (!$('#NewPurchaseOrder_OrderDate').datepicker('getDate')) {
            $('#NewPurchaseOrder_OrderDate').datepicker('setDate', new Date());
        }
    });

    document.getElementById('createPurchaseOrderForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var expectedDeliveryDate = getIsoDateValue('NewPurchaseOrder_ExpectedDeliveryDate');

        var dto = {
            supplierId: document.getElementById('NewPurchaseOrder_SupplierId').value,
            orderDate: getIsoDateValue('NewPurchaseOrder_OrderDate'),
            expectedDeliveryDate: expectedDeliveryDate,
            currency: document.getElementById('NewPurchaseOrder_Currency').value,
            notes: document.getElementById('NewPurchaseOrder_Notes').value
        };

        purchaseOrderApi.create(dto).then(function (order) {
            window.location.href = abp.appPath + 'PurchaseOrders/Detail?id=' + order.id;
        });
    });
})();
