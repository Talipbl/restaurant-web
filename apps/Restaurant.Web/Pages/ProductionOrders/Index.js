(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var productionOrderApi = restaurant.inventory.controllers.productionOrder;

    var canCreate = abp.auth.isGranted('Inventory.ProductionOrders.Create');

    var newProductionOrderButton = document.getElementById('newProductionOrderButton');
    if (newProductionOrderButton && !canCreate) {
        newProductionOrderButton.style.display = 'none';
    }

    abp.dom.initializers.initializeDatepickers($('#ProductionOrdersFilterFromDate, #ProductionOrdersFilterToDate'));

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
        var fromDate = getIsoDateValue('ProductionOrdersFilterFromDate');
        var toDate = getIsoDateValue('ProductionOrdersFilterToDate');

        if (fromDate) result.fromDate = fromDate;
        if (toDate) result.toDate = toDate;

        return result;
    }

    var dataTable = $('#productionOrdersTable').DataTable(
        abp.libs.datatables.normalizeConfiguration({
            serverSide: true,
            paging: true,
            order: [[1, 'desc']],
            searching: false,
            ajax: abp.libs.datatables.createAjax(productionOrderApi.getList, filterInputAction),
            columnDefs: [
                {
                    title: l('ProductionNumber'),
                    data: 'productionNumber'
                },
                {
                    title: l('Date'),
                    data: 'producedAt',
                    render: function (data) {
                        return data ? data.substring(0, 10) : '';
                    }
                },
                {
                    title: l('Recipe'),
                    data: 'recipeName'
                },
                {
                    title: l('TargetQuantity'),
                    data: 'targetQuantity',
                    render: function (data, type, row) {
                        return Number(data || 0) + ' ' + row.portionUnit;
                    }
                },
                {
                    title: l('ActualQuantity'),
                    data: 'actualQuantity',
                    render: function (data, type, row) {
                        return Number(data || 0) + ' ' + row.portionUnit;
                    }
                },
                {
                    title: l('YieldLossQuantity'),
                    data: 'yieldLossQuantity',
                    render: function (data, type, row) {
                        var value = Number(data || 0);
                        var cls = value > 0 ? 'text-danger' : (value < 0 ? 'text-success' : '');
                        return '<span class="' + cls + '">' + value.toFixed(4) + ' ' + row.portionUnit + '</span>';
                    }
                },
                {
                    title: l('TotalComponentCost'),
                    data: 'totalComponentCost',
                    render: function (data, type, row) {
                        return Number(data || 0).toFixed(2) + ' ' + row.currency;
                    }
                },
                {
                    title: l('Actions'),
                    orderable: false,
                    data: null,
                    defaultContent: '',
                    render: function (data, type, row) {
                        return '<a class="btn btn-primary btn-sm" href="' + abp.appPath + 'ProductionOrders/Detail?id=' + row.id + '" title="' + l('ProductionOrderDetail') + '"><i class="fa fa-eye"></i></a>';
                    }
                }
            ]
        })
    );

    $('#ProductionOrdersFilterFromDate, #ProductionOrdersFilterToDate').on('change changeDate', function () { dataTable.ajax.reload(); });

    document.getElementById('ProductionOrdersFilterClearButton').addEventListener('click', function () {
        $('#ProductionOrdersFilterFromDate').datepicker('clearDates');
        $('#ProductionOrdersFilterToDate').datepicker('clearDates');
        dataTable.ajax.reload();
    });

    // --- Create modal ---

    var recipesById = {};
    var lookupsLoaded = false;
    var previewDebounceHandle = null;

    function loadLookupsOnce() {
        if (lookupsLoaded) return;
        lookupsLoaded = true;

        productionOrderApi.getProducibleRecipes().then(function (recipes) {
            var recipeSelect = document.getElementById('NewProductionOrder_RecipeId');
            recipes.forEach(function (r) {
                recipesById[r.id] = r;
            });
            recipeSelect.innerHTML = '<option value="">' + l('SelectRecipe') + '</option>' +
                recipes.map(function (r) {
                    return '<option value="' + r.id + '">' + r.name + '</option>';
                }).join('');
        });
    }

    document.getElementById('newProductionOrderButton').addEventListener('click', loadLookupsOnce);

    function resetRequirementsTable(message) {
        document.getElementById('requirementsTableBody').innerHTML = '';
        var messageEl = document.getElementById('NoRequirementsMessage');
        messageEl.textContent = message || '';
        messageEl.classList.toggle('d-none', !message);
        document.getElementById('createProductionOrderSubmitButton').disabled = true;
    }

    function renderRequirements(requirements) {
        var tbody = document.getElementById('requirementsTableBody');
        var messageEl = document.getElementById('NoRequirementsMessage');

        if (!requirements.length) {
            resetRequirementsTable(l('NoRequirementsMessage') || '-');
            return;
        }

        messageEl.classList.add('d-none');

        var allSufficient = requirements.every(function (r) { return r.isStockSufficient; });

        tbody.innerHTML = requirements.map(function (r) {
            var rowClass = r.isStockSufficient ? '' : 'table-danger';
            return '<tr class="' + rowClass + '">' +
                '<td>' + r.ingredientName + '</td>' +
                '<td>' + Number(r.netQuantity).toFixed(4) + ' ' + r.unitCode + '</td>' +
                '<td>' + Number(r.wasteRate).toFixed(2) + '%</td>' +
                '<td>' + Number(r.grossQuantity).toFixed(4) + ' ' + r.unitCode + '</td>' +
                '<td>' + Number(r.currentStock).toFixed(4) + '</td>' +
                '<td>' + Number(r.estimatedTotalCost).toFixed(2) + '</td>' +
                '</tr>';
        }).join('');

        document.getElementById('createProductionOrderSubmitButton').disabled = !allSufficient;
    }

    function triggerPreview() {
        var recipeId = document.getElementById('NewProductionOrder_RecipeId').value;
        var targetQuantity = parseFloat(document.getElementById('NewProductionOrder_TargetQuantity').value);

        if (!recipeId || !targetQuantity || targetQuantity <= 0) {
            resetRequirementsTable();
            return;
        }

        productionOrderApi.preview({ recipeId: recipeId, targetQuantity: targetQuantity }).then(function (requirements) {
            renderRequirements(requirements);
        }).catch(function () {
            resetRequirementsTable();
        });
    }

    function debouncedPreview() {
        if (previewDebounceHandle) clearTimeout(previewDebounceHandle);
        previewDebounceHandle = setTimeout(triggerPreview, 400);
    }

    document.getElementById('NewProductionOrder_RecipeId').addEventListener('change', function () {
        var recipe = recipesById[this.value];
        var unitLabel = recipe ? recipe.portionUnit : '';
        document.getElementById('NewProductionOrder_PortionUnitLabel').textContent = unitLabel;
        document.getElementById('NewProductionOrder_ActualPortionUnitLabel').textContent = unitLabel;

        if (recipe && !document.getElementById('NewProductionOrder_TargetQuantity').value) {
            document.getElementById('NewProductionOrder_TargetQuantity').value = recipe.portionSize;
        }

        debouncedPreview();
    });

    document.getElementById('NewProductionOrder_TargetQuantity').addEventListener('input', debouncedPreview);

    document.getElementById('createProductionOrderForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var dto = {
            recipeId: document.getElementById('NewProductionOrder_RecipeId').value,
            targetQuantity: parseFloat(document.getElementById('NewProductionOrder_TargetQuantity').value),
            actualQuantity: parseFloat(document.getElementById('NewProductionOrder_ActualQuantity').value),
            notes: document.getElementById('NewProductionOrder_Notes').value
        };

        abp.message.confirm(l('AreYouSureToCreateProductionOrder')).then(function (confirmed) {
            if (!confirmed) return;

            productionOrderApi.create(dto).then(function (productionOrder) {
                window.location.href = abp.appPath + 'ProductionOrders/Detail?id=' + productionOrder.id;
            });
        });
    });
})();
