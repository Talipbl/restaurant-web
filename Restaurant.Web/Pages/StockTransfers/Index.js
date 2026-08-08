(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var stockTransferApi = restaurant.inventory.controllers.stockTransfer;
    var ingredientApi = restaurant.inventory.controllers.ingredient;
    var organizationUnitContextApi = restaurant.shared.controllers.organizationUnitContext;

    var canCreate = abp.auth.isGranted('Inventory.StockTransfers.Create');

    var newStockTransferButton = document.getElementById('newStockTransferButton');
    if (newStockTransferButton && !canCreate) {
        newStockTransferButton.style.display = 'none';
    }

    // StockTransferStatus: Draft=1, Sent=2, Received=3, Cancelled=4
    var statusLabels = {
        1: l('StockTransferStatus:1'),
        2: l('StockTransferStatus:2'),
        3: l('StockTransferStatus:3'),
        4: l('StockTransferStatus:4')
    };

    var statusBadgeClasses = {
        1: 'bg-secondary',
        2: 'bg-warning',
        3: 'bg-success',
        4: 'bg-danger'
    };

    abp.dom.initializers.initializeDatepickers($('#StockTransfersFilterFromDate, #StockTransfersFilterToDate'));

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
        var status = document.getElementById('StockTransfersFilterStatus').value;
        var fromDate = getIsoDateValue('StockTransfersFilterFromDate');
        var toDate = getIsoDateValue('StockTransfersFilterToDate');

        if (status) result.status = status;
        if (fromDate) result.fromDate = fromDate;
        if (toDate) result.toDate = toDate;

        return result;
    }

    var dataTable = $('#stockTransfersTable').DataTable(
        abp.libs.datatables.normalizeConfiguration({
            serverSide: true,
            paging: true,
            order: [[1, 'desc']],
            searching: false,
            ajax: abp.libs.datatables.createAjax(stockTransferApi.getList, filterInputAction),
            columnDefs: [
                {
                    title: l('TransferNumber'),
                    data: 'transferNumber'
                },
                {
                    title: l('Date'),
                    data: 'creationTime',
                    render: function (data) {
                        return data ? data.substring(0, 10) : '';
                    }
                },
                {
                    title: l('SourceBranch'),
                    data: 'sourceOrganizationUnitName'
                },
                {
                    title: l('DestinationBranch'),
                    data: 'destinationOrganizationUnitName'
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
                    title: l('TotalLossAmount'),
                    data: 'totalLossAmount',
                    render: function (data) {
                        return Number(data || 0).toFixed(2);
                    }
                },
                {
                    title: l('Actions'),
                    orderable: false,
                    data: null,
                    defaultContent: '',
                    render: function (data, type, row) {
                        return '<a class="btn btn-primary btn-sm" href="' + abp.appPath + 'StockTransfers/Detail?id=' + row.id + '" title="' + l('StockTransferDetail') + '"><i class="fa fa-eye"></i></a>';
                    }
                }
            ]
        })
    );

    document.getElementById('StockTransfersFilterStatus').addEventListener('change', function () { dataTable.ajax.reload(); });
    $('#StockTransfersFilterFromDate, #StockTransfersFilterToDate').on('change changeDate', function () { dataTable.ajax.reload(); });

    document.getElementById('StockTransfersFilterClearButton').addEventListener('click', function () {
        document.getElementById('StockTransfersFilterStatus').value = '';
        $('#StockTransfersFilterFromDate').datepicker('clearDates');
        $('#StockTransfersFilterToDate').datepicker('clearDates');
        dataTable.ajax.reload();
    });

    // --- Create modal ---

    var ingredientDefinitionsById = {};
    var pendingLines = [];

    var lookupsLoaded = false;

    function loadLookupsOnce() {
        if (lookupsLoaded) return;
        lookupsLoaded = true;

        organizationUnitContextApi.get().then(function (context) {
            var destinationSelect = document.getElementById('NewStockTransfer_DestinationOrganizationUnitId');
            var options = context.accessibleOrganizationUnits
                .filter(function (ou) { return ou.id !== context.currentOrganizationUnitId; })
                .map(function (ou) { return '<option value="' + ou.id + '">' + ou.displayName + '</option>'; })
                .join('');
            destinationSelect.innerHTML = '<option value="">' + l('SelectDestinationBranch') + '</option>' + options;
        });

        ingredientApi.getDefinitionLookup().then(function (definitions) {
            var ingredientSelect = document.getElementById('NewLine_IngredientDefinitionId');
            definitions.forEach(function (d) {
                ingredientDefinitionsById[d.id] = d;
            });
            ingredientSelect.innerHTML = '<option value="">' + l('SelectIngredient') + '</option>' +
                definitions.map(function (d) {
                    return '<option value="' + d.id + '">' + d.name + ' (' + d.code + ')</option>';
                }).join('');
        });
    }

    document.getElementById('newStockTransferButton').addEventListener('click', loadLookupsOnce);

    document.getElementById('NewLine_IngredientDefinitionId').addEventListener('change', function () {
        var definition = ingredientDefinitionsById[this.value];
        var unitSelect = document.getElementById('NewLine_UnitCode');
        var codes = definition ? definition.purchaseUnitCodes : [];
        unitSelect.innerHTML = codes.map(function (code) { return '<option value="' + code + '">' + code + '</option>'; }).join('');
    });

    function renderPendingLines() {
        var tbody = document.getElementById('newLinesTableBody');
        document.getElementById('NoNewLinesMessage').classList.toggle('d-none', pendingLines.length > 0);

        tbody.innerHTML = pendingLines.map(function (line, index) {
            var definition = ingredientDefinitionsById[line.ingredientDefinitionId];
            return '<tr>' +
                '<td>' + (definition ? definition.name + ' (' + definition.code + ')' : line.ingredientDefinitionId) + '</td>' +
                '<td>' + line.sentQuantity + ' ' + line.unitCode + '</td>' +
                '<td><button type="button" class="btn btn-outline-danger btn-sm action-remove-pending-line" data-index="' + index + '"><i class="fa fa-trash"></i></button></td>' +
                '</tr>';
        }).join('');
    }

    document.getElementById('addTransferLineButton').addEventListener('click', function () {
        var ingredientDefinitionId = document.getElementById('NewLine_IngredientDefinitionId').value;
        var quantity = parseFloat(document.getElementById('NewLine_Quantity').value);
        var unitCode = document.getElementById('NewLine_UnitCode').value;

        if (!ingredientDefinitionId || !quantity || quantity <= 0 || !unitCode) {
            return;
        }

        if (pendingLines.some(function (l) { return l.ingredientDefinitionId === ingredientDefinitionId; })) {
            return;
        }

        pendingLines.push({ ingredientDefinitionId: ingredientDefinitionId, sentQuantity: quantity, unitCode: unitCode });
        renderPendingLines();

        document.getElementById('NewLine_IngredientDefinitionId').value = '';
        document.getElementById('NewLine_Quantity').value = '';
        document.getElementById('NewLine_UnitCode').innerHTML = '';
    });

    $('#newLinesTableBody').on('click', '.action-remove-pending-line', function () {
        var index = parseInt($(this).data('index'), 10);
        pendingLines.splice(index, 1);
        renderPendingLines();
    });

    document.getElementById('createStockTransferForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var dto = {
            destinationOrganizationUnitId: document.getElementById('NewStockTransfer_DestinationOrganizationUnitId').value,
            notes: document.getElementById('NewStockTransfer_Notes').value,
            lines: pendingLines.map(function (l) {
                return { ingredientDefinitionId: l.ingredientDefinitionId, sentQuantity: l.sentQuantity, unitCode: l.unitCode };
            })
        };

        stockTransferApi.create(dto).then(function (stockTransfer) {
            window.location.href = abp.appPath + 'StockTransfers/Detail?id=' + stockTransfer.id;
        });
    });
})();
