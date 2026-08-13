(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');
    var productionOrderApi = restaurant.inventory.controllers.productionOrder;
    var id = document.getElementById('ProductionOrderId').value;

    function renderLines(productionOrder) {
        var tbody = document.getElementById('linesTableBody');
        tbody.innerHTML = productionOrder.lines.map(function (line) {
            return '<tr>' +
                '<td>' + line.ingredientName + '</td>' +
                '<td>' + Number(line.netQuantity).toFixed(4) + ' ' + line.unitCode + '</td>' +
                '<td>' + Number(line.wasteRate).toFixed(2) + '%</td>' +
                '<td>' + Number(line.grossQuantity).toFixed(4) + ' ' + line.unitCode + '</td>' +
                '<td>' + Number(line.unitCost).toFixed(4) + '</td>' +
                '<td>' + Number(line.totalCost).toFixed(2) + '</td>' +
                '</tr>';
        }).join('');
    }

    productionOrderApi.get(id).then(function (productionOrder) {
        document.getElementById('ProductionOrderHeaderNumber').textContent = productionOrder.productionNumber;
        document.getElementById('ProductionOrderRecipeName').textContent = productionOrder.recipeName;
        document.getElementById('ProductionOrderProducedAt').textContent = productionOrder.producedAt ? productionOrder.producedAt.substring(0, 10) : '';
        document.getElementById('ProductionOrderTargetQuantity').textContent = Number(productionOrder.targetQuantity).toFixed(4) + ' ' + productionOrder.portionUnit;
        document.getElementById('ProductionOrderActualQuantity').textContent = Number(productionOrder.actualQuantity).toFixed(4) + ' ' + productionOrder.portionUnit;

        var yieldLoss = Number(productionOrder.yieldLossQuantity);
        var yieldLossEl = document.getElementById('ProductionOrderYieldLossQuantity');
        yieldLossEl.textContent = yieldLoss.toFixed(4) + ' ' + productionOrder.portionUnit;
        yieldLossEl.className = yieldLoss > 0 ? 'text-danger' : (yieldLoss < 0 ? 'text-success' : '');

        document.getElementById('ProductionOrderUnitCost').textContent = Number(productionOrder.unitCost).toFixed(4) + ' ' + productionOrder.currency;
        document.getElementById('ProductionOrderTotalComponentCost').textContent = Number(productionOrder.totalComponentCost).toFixed(2) + ' ' + productionOrder.currency;
        document.getElementById('ProductionOrderNotes').textContent = productionOrder.notes || '-';

        renderLines(productionOrder);
    });
})();
