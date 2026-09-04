(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var stockCountApi = restaurant.inventory.controllers.stockCount;
    var ingredientApi = restaurant.inventory.controllers.ingredient;

    var canCreate = abp.auth.isGranted('Inventory.StockCounts.Create');

    var newStockCountButton = document.getElementById('newStockCountButton');
    if (newStockCountButton && !canCreate) {
        newStockCountButton.style.display = 'none';
    }

    // StockCountStatus: Draft=1, Counting=2, Approved=3, Cancelled=4
    var statusLabels = {
        1: l('StockCountStatus:1'),
        2: l('StockCountStatus:2'),
        3: l('StockCountStatus:3'),
        4: l('StockCountStatus:4')
    };

    var statusBadgeClasses = {
        1: 'bg-secondary',
        2: 'bg-warning',
        3: 'bg-success',
        4: 'bg-danger'
    };

    // ABP'nin global datepicker enhancer'ı $(document).ready içinde çalışır (bkz. diğer Index.js
    // dosyalarındaki aynı gerekçe) - burada da açıkça başlatılıyor.
    abp.dom.initializers.initializeDatepickers($('#StockCountsFilterFromDate, #StockCountsFilterToDate'));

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
        var status = document.getElementById('StockCountsFilterStatus').value;
        var fromDate = getIsoDateValue('StockCountsFilterFromDate');
        var toDate = getIsoDateValue('StockCountsFilterToDate');

        if (status) result.status = status;
        if (fromDate) result.fromDate = fromDate;
        if (toDate) result.toDate = toDate;

        return result;
    }

    var dataTable = $('#stockCountsTable').DataTable(
        abp.libs.datatables.normalizeConfiguration({
            serverSide: true,
            paging: true,
            order: [[1, 'desc']],
            searching: false,
            ajax: abp.libs.datatables.createAjax(stockCountApi.getList, filterInputAction),
            columnDefs: [
                {
                    title: l('CountNumber'),
                    data: 'countNumber'
                },
                {
                    title: l('Date'),
                    data: 'creationTime',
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
                    title: l('FullCount'),
                    data: 'isFullCount',
                    render: function (data) {
                        return data ? '<i class="fa fa-check text-success"></i>' : '<i class="fa fa-minus text-muted"></i>';
                    }
                },
                {
                    title: l('TotalDifferenceAmount'),
                    data: 'totalDifferenceAmount',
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
                        return '<a class="btn btn-primary btn-sm" href="' + abp.appPath + 'StockCounts/Detail?id=' + row.id + '" title="' + l('StockCountDetail') + '"><i class="fa fa-eye"></i></a>';
                    }
                }
            ]
        })
    );

    document.getElementById('StockCountsFilterStatus').addEventListener('change', function () { dataTable.ajax.reload(); });
    $('#StockCountsFilterFromDate, #StockCountsFilterToDate').on('change changeDate', function () { dataTable.ajax.reload(); });

    document.getElementById('StockCountsFilterClearButton').addEventListener('click', function () {
        document.getElementById('StockCountsFilterStatus').value = '';
        $('#StockCountsFilterFromDate').datepicker('clearDates');
        $('#StockCountsFilterToDate').datepicker('clearDates');
        dataTable.ajax.reload();
    });

    // --- Create modal ---

    var ingredientPickerLoaded = false;

    function loadIngredientPickerOnce() {
        if (ingredientPickerLoaded) return;
        ingredientPickerLoaded = true;

        ingredientApi.getLookup().then(function (ingredients) {
            var html = ingredients.map(function (i) {
                return '<div class="form-check">' +
                    '<input class="form-check-input ingredient-picker-item" type="checkbox" value="' + i.id + '" id="ingredient_' + i.id + '" />' +
                    '<label class="form-check-label" for="ingredient_' + i.id + '">' + i.name + ' (' + i.code + ')</label>' +
                    '</div>';
            }).join('');

            document.getElementById('NewStockCount_IngredientPicker').innerHTML =
                html || '<span class="text-muted">' + l('NoIngredientsFound') + '</span>';
        });
    }

    document.querySelectorAll('input[name="countScope"]').forEach(function (radio) {
        radio.addEventListener('change', function () {
            var isPartial = document.getElementById('NewStockCount_PartialCount').checked;
            document.getElementById('NewStockCount_IngredientPickerWrapper').classList.toggle('d-none', !isPartial);
            if (isPartial) {
                loadIngredientPickerOnce();
            }
        });
    });

    document.getElementById('createStockCountForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var isFullCount = document.getElementById('NewStockCount_FullCount').checked;

        var dto = {
            isFullCount: isFullCount,
            notes: document.getElementById('NewStockCount_Notes').value
        };

        if (!isFullCount) {
            dto.ingredientIds = Array.from(document.querySelectorAll('.ingredient-picker-item:checked')).map(function (cb) {
                return cb.value;
            });
        }

        stockCountApi.create(dto).then(function (stockCount) {
            window.location.href = abp.appPath + 'StockCounts/Detail?id=' + stockCount.id;
        });
    });
})();
