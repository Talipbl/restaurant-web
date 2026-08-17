(function () {
    'use strict';

    var l = abp.localization.getResource('Order');

    var orderApi = restaurant.order.controllers.order;
    var tableApi = restaurant.order.controllers.table;

    var canCreate = abp.auth.isGranted('Order.Orders.Create');
    var canCancel = abp.auth.isGranted('Order.Orders.Cancel');

    var newOrderButton = document.getElementById('newOrderButton');
    if (newOrderButton && !canCreate) {
        newOrderButton.style.display = 'none';
    }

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

    var serviceTypeLabels = {
        1: l('ServiceTypeDineIn'),
        2: l('ServiceTypeTakeaway'),
        3: l('ServiceTypePickUp')
    };

    function filterInputAction() {
        var result = {};
        var filterText = document.getElementById('OrdersFilterText').value;
        var status = document.getElementById('OrdersFilterStatus').value;
        var serviceType = document.getElementById('OrdersFilterServiceType').value;
        var fromDate = document.getElementById('OrdersFilterFromDate').value;
        var toDate = document.getElementById('OrdersFilterToDate').value;

        if (filterText) result.filter = filterText;
        if (status) result.status = status;
        if (serviceType) result.serviceType = serviceType;
        if (fromDate) result.fromDate = fromDate;
        if (toDate) result.toDate = toDate;

        return result;
    }

    var dataTable = $('#ordersTable').DataTable(
        abp.libs.datatables.normalizeConfiguration({
            serverSide: true,
            paging: true,
            order: [[4, 'desc']],
            searching: false,
            ajax: abp.libs.datatables.createAjax(orderApi.getList, filterInputAction),
            columnDefs: [
                {
                    title: l('OrderNumber'),
                    data: 'orderNumber'
                },
                {
                    title: l('ServiceType'),
                    data: 'serviceType',
                    render: function (data) {
                        return serviceTypeLabels[data] || data;
                    }
                },
                {
                    title: l('Status'),
                    data: 'status',
                    render: function (data) {
                        var cls = statusBadgeClasses[data] || 'bg-secondary';
                        return '<span class="badge ' + cls + '">' + (statusLabels[data] || data) + '</span>';
                    }
                },
                {
                    title: l('TotalAmount'),
                    data: 'totalAmount',
                    render: function (data) {
                        return Number(data).toFixed(2);
                    }
                },
                {
                    title: l('CreationTime'),
                    data: 'creationTime',
                    render: function (data) {
                        return new Date(data).toLocaleString();
                    }
                },
                {
                    title: l('Actions'),
                    orderable: false,
                    data: null,
                    defaultContent: '',
                    render: function (data, type, row) {
                        var html = '<div class="d-flex gap-1">';

                        html += '<a class="btn btn-primary btn-sm" href="' + abp.appPath + 'Orders/Detail?id=' + row.id + '" title="' + l('ViewDetail') + '"><i class="fa fa-eye"></i></a>';

                        if (canCancel && row.status === 1) {
                            html += '<button type="button" class="btn btn-danger btn-sm action-cancel" title="' + l('Cancel') + '"><i class="fa fa-ban"></i></button>';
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

    document.getElementById('OrdersFilterText').addEventListener('input', reloadTableDebounced);

    ['OrdersFilterStatus', 'OrdersFilterServiceType', 'OrdersFilterFromDate', 'OrdersFilterToDate'].forEach(function (id) {
        document.getElementById(id).addEventListener('change', function () {
            dataTable.ajax.reload();
        });
    });

    document.getElementById('OrdersFilterClearButton').addEventListener('click', function () {
        document.getElementById('OrdersFilterText').value = '';
        document.getElementById('OrdersFilterStatus').value = '';
        document.getElementById('OrdersFilterServiceType').value = '';
        document.getElementById('OrdersFilterFromDate').value = '';
        document.getElementById('OrdersFilterToDate').value = '';
        dataTable.ajax.reload();
    });

    // --- Row action buttons ---

    var ordersTableBody = $('#ordersTable tbody');

    ordersTableBody.on('click', '.action-cancel', function () {
        var record = dataTable.row($(this).closest('tr')).data();
        abp.message.confirm(l('AreYouSureToCancelOrder')).then(function (confirmed) {
            if (confirmed) {
                // Listeden hızlı iptal - satır bazlı zayi sebebi toplama arayüzü yok, bu yüzden
                // yalnızca hiç mutfağa gönderilmemiş satırı olan siparişler için güvenli (fired
                // satır varsa sunucu WasteReasonRequired ile reddeder - bkz. Order.Cancel).
                orderApi.cancel(record.id, { wasteReason: null, wasteReasonNote: null }).then(function () {
                    abp.notify.success(l('SuccessfullyCancelled'));
                    dataTable.ajax.reload();
                });
            }
        });
    });

    // --- Create modal ---

    var createOrderModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('createOrderModal'));
    var serviceTypeSelect = document.getElementById('NewOrder_ServiceType');
    var tableGroup = document.getElementById('NewOrder_TableGroup');
    var tableSelect = document.getElementById('NewOrder_TableId');

    function toggleTableGroup() {
        var isDineIn = serviceTypeSelect.value === '1';
        tableGroup.classList.toggle('d-none', !isDineIn);
        tableSelect.required = isDineIn;

        if (isDineIn) {
            loadFreeTables();
        }
    }

    function loadFreeTables() {
        tableApi.getList({ isOccupied: false, maxResultCount: 1000, sorting: 'number' }).then(function (result) {
            tableSelect.innerHTML = '<option value="">' + l('SelectTable') + '</option>';
            result.items.forEach(function (t) {
                var option = document.createElement('option');
                option.value = t.id;
                option.text = t.number;
                tableSelect.appendChild(option);
            });
        });
    }

    serviceTypeSelect.addEventListener('change', toggleTableGroup);

    document.getElementById('newOrderButton').addEventListener('click', function () {
        document.getElementById('createOrderForm').reset();
        toggleTableGroup();
    });

    document.getElementById('createOrderForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var input = {
            serviceType: parseInt(serviceTypeSelect.value, 10),
            tableId: tableSelect.value || null,
            salesChannel: parseInt(document.getElementById('NewOrder_SalesChannel').value, 10)
        };

        orderApi.create(input).then(function (order) {
            createOrderModal.hide();
            window.location.href = abp.appPath + 'Orders/Detail?id=' + order.id;
        });
    });
})();
