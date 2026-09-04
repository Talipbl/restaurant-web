(function () {
    'use strict';

    var l = abp.localization.getResource('Inventory');

    var stockTransferApi = restaurant.inventory.controllers.stockTransfer;
    var organizationUnitContextApi = restaurant.shared.controllers.organizationUnitContext;

    var canSend = abp.auth.isGranted('Inventory.StockTransfers.Send');
    var canReceive = abp.auth.isGranted('Inventory.StockTransfers.Receive');
    var canCancel = abp.auth.isGranted('Inventory.StockTransfers.Cancel');

    var stockTransferId = document.getElementById('StockTransferId').value;

    // Gönderim yalnızca kaynak şubenin, teslim alma/iptal yalnızca hedef şubenin ambient OU'suyla
    // yapılabilir (bkz. StockTransferAppService.EnsureCurrentBranchIs) - butonlar bu yüzden
    // izne EK olarak o anki şubeye göre de gizlenir.
    var currentOrganizationUnitId = null;
    var currentOrganizationUnitLoaded = organizationUnitContextApi.get().then(function (context) {
        currentOrganizationUnitId = context.currentOrganizationUnitId;
    });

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

    var currentStockTransfer = null;

    function formatDateTime(value) {
        return value ? value.substring(0, 16).replace('T', ' ') : '-';
    }

    function formatQuantity(value) {
        return value == null ? '-' : Number(value).toFixed(4);
    }

    function isSent(stockTransfer) {
        return stockTransfer.status === 2;
    }

    function renderHeader(stockTransfer) {
        document.getElementById('StockTransferHeaderNumber').textContent = stockTransfer.transferNumber;
        document.getElementById('StockTransferStatusBadge').innerHTML =
            '<span class="badge ' + (statusBadgeClasses[stockTransfer.status] || 'bg-secondary') + '">' +
            (statusLabels[stockTransfer.status] || stockTransfer.status) + '</span>';
        document.getElementById('StockTransferSourceBranch').textContent = stockTransfer.sourceOrganizationUnitName;
        document.getElementById('StockTransferDestinationBranch').textContent = stockTransfer.destinationOrganizationUnitName;
        document.getElementById('StockTransferSentAt').textContent = formatDateTime(stockTransfer.sentAt);
        document.getElementById('StockTransferReceivedAt').textContent = formatDateTime(stockTransfer.receivedAt);
        document.getElementById('StockTransferTotalLossAmount').textContent = Number(stockTransfer.totalLossAmount || 0).toFixed(2);
        document.getElementById('StockTransferNotes').textContent = stockTransfer.notes || '-';

        var isSourceBranch = currentOrganizationUnitId === stockTransfer.sourceOrganizationUnitId;
        var isDestinationBranch = currentOrganizationUnitId === stockTransfer.destinationOrganizationUnitId;

        document.getElementById('sendStockTransferButton').classList.toggle('d-none', !(canSend && isSourceBranch && stockTransfer.status === 1));
        document.getElementById('receiveStockTransferButton').classList.toggle('d-none', !(canReceive && isDestinationBranch && isSent(stockTransfer)));
        document.getElementById('cancelStockTransferButton').classList.toggle('d-none', !(canCancel && isDestinationBranch && (stockTransfer.status === 1 || stockTransfer.status === 2)));
    }

    function renderLines(stockTransfer) {
        var isDestinationBranch = currentOrganizationUnitId === stockTransfer.destinationOrganizationUnitId;
        var receivable = canReceive && isDestinationBranch && isSent(stockTransfer);

        var html = stockTransfer.lines.map(function (line) {
            var lossClass = line.transferLossQuantity > 0 ? 'text-danger' : '';

            return '<tr data-line-id="' + line.id + '">' +
                '<td>' + line.ingredientName + ' (' + line.ingredientCode + ')</td>' +
                '<td>' + formatQuantity(line.sentQuantity) + ' ' + line.unitCode + '</td>' +
                '<td>' +
                (receivable
                    ? '<input type="number" step="0.0001" min="0" max="' + line.sentQuantity + '" class="form-control form-control-sm received-quantity-input" value="' + line.sentQuantity + '" />'
                    : (line.receivedQuantity == null ? '-' : formatQuantity(line.receivedQuantity) + ' ' + line.unitCode)) +
                '</td>' +
                '<td class="' + lossClass + '">' + (line.transferLossQuantity == null ? '-' : formatQuantity(line.transferLossQuantity) + ' ' + line.unitCode) + '</td>' +
                '<td class="' + lossClass + '">' + (line.transferLossAmount == null ? '-' : Number(line.transferLossAmount).toFixed(2)) + '</td>' +
                '</tr>';
        }).join('');

        document.getElementById('linesTableBody').innerHTML = html;
    }

    function render(stockTransfer) {
        currentStockTransfer = stockTransfer;
        renderHeader(stockTransfer);
        renderLines(stockTransfer);
    }

    function loadStockTransfer() {
        return currentOrganizationUnitLoaded.then(function () {
            return stockTransferApi.get(stockTransferId).then(render);
        });
    }

    document.getElementById('sendStockTransferButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToSendStockTransfer')).then(function (confirmed) {
            if (confirmed) {
                stockTransferApi.send(stockTransferId).then(render);
            }
        });
    });

    document.getElementById('receiveStockTransferButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToReceiveStockTransfer')).then(function (confirmed) {
            if (!confirmed) return;

            var lines = Array.from(document.querySelectorAll('#linesTableBody tr')).map(function (row) {
                return {
                    lineId: parseInt(row.getAttribute('data-line-id'), 10),
                    receivedQuantity: parseFloat(row.querySelector('.received-quantity-input').value) || 0
                };
            });

            stockTransferApi.receive(stockTransferId, { lines: lines }).then(render);
        });
    });

    document.getElementById('cancelStockTransferButton').addEventListener('click', function () {
        abp.message.confirm(l('AreYouSureToCancelStockTransfer')).then(function (confirmed) {
            if (confirmed) {
                stockTransferApi.cancel(stockTransferId).then(render);
            }
        });
    });

    loadStockTransfer();
})();
