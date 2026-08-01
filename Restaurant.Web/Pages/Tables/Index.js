(function () {
    'use strict';

    var l = abp.localization.getResource('Order');

    var tableApi = restaurant.order.controllers.table;

    var canCreate = abp.auth.isGranted('Order.Tables.Create');
    var canUpdate = abp.auth.isGranted('Order.Tables.Update');
    var canDelete = abp.auth.isGranted('Order.Tables.Delete');

    var newTableButton = document.getElementById('newTableButton');
    if (newTableButton && !canCreate) {
        newTableButton.style.display = 'none';
    }

    function filterInputAction() {
        var result = {};
        var filterText = document.getElementById('TablesFilterText').value;
        var isOccupied = document.getElementById('TablesFilterIsOccupied').value;

        if (filterText) result.filter = filterText;
        if (isOccupied) result.isOccupied = isOccupied;

        return result;
    }

    var dataTable = $('#tablesTable').DataTable(
        abp.libs.datatables.normalizeConfiguration({
            serverSide: true,
            paging: true,
            order: [[0, 'asc']],
            searching: false,
            ajax: abp.libs.datatables.createAjax(tableApi.getList, filterInputAction),
            columnDefs: [
                {
                    title: l('TableNumber'),
                    data: 'number'
                },
                {
                    title: l('Status'),
                    data: 'isOccupied',
                    render: function (data) {
                        return data
                            ? '<span class="badge bg-danger">' + l('Occupied') + '</span>'
                            : '<span class="badge bg-success">' + l('Free') + '</span>';
                    }
                },
                {
                    title: l('Actions'),
                    orderable: false,
                    data: null,
                    defaultContent: '',
                    render: function (data, type, row) {
                        var html = '<div class="d-flex gap-1">';

                        if (canUpdate) {
                            html += '<button type="button" class="btn btn-primary btn-sm action-edit" title="' + l('Edit') + '"><i class="fa fa-edit"></i></button>';
                        }

                        if (canDelete) {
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

    document.getElementById('TablesFilterText').addEventListener('input', reloadTableDebounced);

    document.getElementById('TablesFilterIsOccupied').addEventListener('change', function () {
        dataTable.ajax.reload();
    });

    document.getElementById('TablesFilterClearButton').addEventListener('click', function () {
        document.getElementById('TablesFilterText').value = '';
        document.getElementById('TablesFilterIsOccupied').value = '';
        dataTable.ajax.reload();
    });

    // --- Row action buttons (event delegation, since rows are re-rendered on each reload) ---

    var tablesTableBody = $('#tablesTable tbody');

    tablesTableBody.on('click', '.action-edit', function () {
        var record = dataTable.row($(this).closest('tr')).data();
        openEditModal(record);
    });

    tablesTableBody.on('click', '.action-delete', function () {
        var record = dataTable.row($(this).closest('tr')).data();
        abp.message.confirm(l('AreYouSureToDelete')).then(function (confirmed) {
            if (confirmed) {
                tableApi['delete'](record.id).then(function () {
                    abp.notify.success(l('SuccessfullyDeleted'));
                    dataTable.ajax.reload();
                });
            }
        });
    });

    // --- Edit modal ---

    var editTableModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('editTableModal'));

    function openEditModal(record) {
        document.getElementById('EditingTableId').value = record.id;
        document.getElementById('EditingTable_Number').value = record.number;
        editTableModal.show();
    }

    function buildUpdateTableDto() {
        return {
            number: document.getElementById('EditingTable_Number').value
        };
    }

    document.getElementById('editTableForm').addEventListener('submit', function (e) {
        e.preventDefault();
        var id = document.getElementById('EditingTableId').value;
        tableApi.update(id, buildUpdateTableDto()).then(function () {
            editTableModal.hide();
            dataTable.ajax.reload();
        });
    });

    // --- Create modal ---

    var createTableModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('createTableModal'));

    function buildCreateTableDto() {
        return {
            number: document.getElementById('NewTable_Number').value
        };
    }

    document.getElementById('createTableForm').addEventListener('submit', function (e) {
        e.preventDefault();
        tableApi.create(buildCreateTableDto()).then(function () {
            createTableModal.hide();
            document.getElementById('createTableForm').reset();
            dataTable.ajax.reload();
        });
    });
})();
