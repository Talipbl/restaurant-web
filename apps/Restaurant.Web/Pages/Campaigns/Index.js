(function () {
    'use strict';

    var l = abp.localization.getResource('Product');

    var campaignApi = restaurant.products.controllers.campaign;
    var productApi = restaurant.products.controllers.product;
    var categoryApi = restaurant.products.controllers.productCategory;
    var menuApi = restaurant.products.controllers.menu;

    var canCreate = abp.auth.isGranted('Product.Products.Create');
    var canUpdate = abp.auth.isGranted('Product.Products.Update');
    var canDelete = abp.auth.isGranted('Product.Products.Delete');

    var newCampaignButton = document.getElementById('newCampaignButton');
    if (newCampaignButton && !canCreate) {
        newCampaignButton.style.display = 'none';
    }

    var discountTypeLabels = {
        1: l('DiscountTypePercentage'),
        2: l('DiscountTypeFixedAmount')
    };

    var campaignModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('campaignModal'));
    var variantSelect = document.getElementById('Campaign_ProductVariantIds');
    var categorySelect = document.getElementById('Campaign_CategoryIds');
    var menuSelect = document.getElementById('Campaign_MenuIds');
    var campaignsById = {};

    function loadLookupsAsync() {
        return Promise.all([
            productApi.getLookup().then(function (variants) {
                variantSelect.innerHTML = variants.map(function (v) {
                    return '<option value="' + v.id + '">' + v.name + '</option>';
                }).join('');
            }),
            categoryApi.getLookup().then(function (categories) {
                categorySelect.innerHTML = categories.map(function (c) {
                    return '<option value="' + c.id + '">' + c.name + '</option>';
                }).join('');
            }),
            menuApi.getList().then(function (menus) {
                menuSelect.innerHTML = menus.map(function (m) {
                    return '<option value="' + m.id + '">' + m.name + '</option>';
                }).join('');
            })
        ]);
    }

    // --- List rendering ---

    function loadListAsync() {
        return campaignApi.getList().then(function (campaigns) {
            campaignsById = {};
            campaigns.forEach(function (c) { campaignsById[c.id] = c; });
            renderTable(campaigns);
        });
    }

    function formatTime(t) {
        return t ? t.substring(0, 5) : '-';
    }

    function formatDate(d) {
        return d ? d.substring(0, 10) : '-';
    }

    function formatDiscountValue(campaign) {
        return campaign.discountType === 1
            ? campaign.discountValue + '%'
            : campaign.discountValue;
    }

    function renderTable(campaigns) {
        var tbody = document.getElementById('campaignsTableBody');
        tbody.innerHTML = '';

        document.getElementById('NoCampaignsMessage').classList.toggle('d-none', campaigns.length > 0);

        campaigns.forEach(function (campaign) {
            var tr = document.createElement('tr');

            var statusBadge = campaign.isActive
                ? '<span class="badge bg-success">' + l('Active') + '</span>'
                : '<span class="badge bg-secondary">' + l('Passive') + '</span>';

            var actions = [];
            if (canUpdate) {
                actions.push('<button type="button" class="btn btn-sm btn-outline-primary action-edit" data-id="' + campaign.id + '" title="' + l('Edit') + '"><i class="fa fa-pen"></i></button>');
                actions.push('<button type="button" class="btn btn-sm btn-outline-secondary action-toggle-active" data-id="' + campaign.id + '" title="' + (campaign.isActive ? l('Deactivate') : l('Activate')) + '"><i class="fa fa-power-off"></i></button>');
            }
            if (canDelete) {
                actions.push('<button type="button" class="btn btn-sm btn-outline-danger action-delete" data-id="' + campaign.id + '" title="' + l('Delete') + '"><i class="fa fa-trash"></i></button>');
            }

            tr.innerHTML =
                '<td>' + campaign.name + '</td>' +
                '<td>' + campaign.code + '</td>' +
                '<td>' + discountTypeLabels[campaign.discountType] + '</td>' +
                '<td>' + formatDiscountValue(campaign) + '</td>' +
                '<td>' + formatTime(campaign.startTime) + '</td>' +
                '<td>' + formatTime(campaign.endTime) + '</td>' +
                '<td>' + formatDate(campaign.validFrom) + '</td>' +
                '<td>' + formatDate(campaign.validTo) + '</td>' +
                '<td>' + statusBadge + '</td>' +
                '<td><div class="d-flex gap-1">' + actions.join('') + '</div></td>';

            tbody.appendChild(tr);
        });
    }

    loadLookupsAsync().then(loadListAsync);

    // --- Create/Edit modal ---

    function resetForm() {
        document.getElementById('campaignForm').reset();
        document.getElementById('Campaign_Id').value = '';
        document.getElementById('Campaign_DiscountType').value = '1';
        document.querySelectorAll('.campaign-day-checkbox').forEach(function (cb) { cb.checked = true; });
        document.querySelectorAll('.campaign-channel-checkbox').forEach(function (cb) { cb.checked = false; });
        document.querySelectorAll('.campaign-branch-checkbox').forEach(function (cb) { cb.checked = false; });
        Array.prototype.forEach.call(variantSelect.options, function (o) { o.selected = false; });
        Array.prototype.forEach.call(categorySelect.options, function (o) { o.selected = false; });
        Array.prototype.forEach.call(menuSelect.options, function (o) { o.selected = false; });
    }

    newCampaignButton.addEventListener('click', function () {
        resetForm();
        document.getElementById('campaignModalTitle').textContent = l('NewCampaign');
        campaignModal.show();
    });

    function openEditModal(campaign) {
        resetForm();
        document.getElementById('campaignModalTitle').textContent = l('EditCampaign');
        document.getElementById('Campaign_Id').value = campaign.id;
        document.getElementById('Campaign_Name').value = campaign.name;
        document.getElementById('Campaign_Code').value = campaign.code;
        document.getElementById('Campaign_DisplayOrder').value = campaign.displayOrder;
        document.getElementById('Campaign_DiscountType').value = campaign.discountType;
        document.getElementById('Campaign_DiscountValue').value = campaign.discountValue;
        document.getElementById('Campaign_StartTime').value = campaign.startTime ? campaign.startTime.substring(0, 5) : '';
        document.getElementById('Campaign_EndTime').value = campaign.endTime ? campaign.endTime.substring(0, 5) : '';
        document.getElementById('Campaign_ValidFrom').value = campaign.validFrom ? campaign.validFrom.substring(0, 10) : '';
        document.getElementById('Campaign_ValidTo').value = campaign.validTo ? campaign.validTo.substring(0, 10) : '';

        document.querySelectorAll('.campaign-day-checkbox').forEach(function (cb) {
            cb.checked = (campaign.applicableDays & parseInt(cb.value, 10)) !== 0;
        });
        document.querySelectorAll('.campaign-channel-checkbox').forEach(function (cb) {
            cb.checked = campaign.salesChannels.indexOf(parseInt(cb.value, 10)) !== -1;
        });
        document.querySelectorAll('.campaign-branch-checkbox').forEach(function (cb) {
            cb.checked = campaign.organizationUnitIds.indexOf(cb.value) !== -1;
        });

        Array.prototype.forEach.call(variantSelect.options, function (o) {
            o.selected = campaign.productVariantIds.indexOf(o.value) !== -1;
        });
        Array.prototype.forEach.call(categorySelect.options, function (o) {
            o.selected = campaign.categoryIds.indexOf(o.value) !== -1;
        });
        Array.prototype.forEach.call(menuSelect.options, function (o) {
            o.selected = campaign.menuIds.indexOf(o.value) !== -1;
        });

        campaignModal.show();
    }

    function collectDaysBitmask() {
        var sum = 0;
        document.querySelectorAll('.campaign-day-checkbox:checked').forEach(function (cb) {
            sum += parseInt(cb.value, 10);
        });
        return sum;
    }

    function collectCheckedValues(selector) {
        return Array.prototype.map.call(
            document.querySelectorAll(selector),
            function (cb) { return cb.value; }
        );
    }

    function collectSelectedValues(select) {
        return Array.prototype.filter.call(select.options, function (o) { return o.selected; })
            .map(function (o) { return o.value; });
    }

    function collectFormInput() {
        var startTime = document.getElementById('Campaign_StartTime').value;
        var endTime = document.getElementById('Campaign_EndTime').value;
        var validFrom = document.getElementById('Campaign_ValidFrom').value;
        var validTo = document.getElementById('Campaign_ValidTo').value;

        return {
            name: document.getElementById('Campaign_Name').value,
            code: document.getElementById('Campaign_Code').value,
            displayOrder: parseInt(document.getElementById('Campaign_DisplayOrder').value || '0', 10),
            discountType: parseInt(document.getElementById('Campaign_DiscountType').value, 10),
            discountValue: parseFloat(document.getElementById('Campaign_DiscountValue').value || '0'),
            startTime: startTime || null,
            endTime: endTime || null,
            validFrom: validFrom || null,
            validTo: validTo || null,
            applicableDays: collectDaysBitmask(),
            organizationUnitIds: collectCheckedValues('.campaign-branch-checkbox:checked'),
            salesChannels: collectCheckedValues('.campaign-channel-checkbox:checked').map(function (v) { return parseInt(v, 10); }),
            productVariantIds: collectSelectedValues(variantSelect),
            categoryIds: collectSelectedValues(categorySelect),
            menuIds: collectSelectedValues(menuSelect)
        };
    }

    document.getElementById('campaignForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var id = document.getElementById('Campaign_Id').value;
        var input = collectFormInput();

        var request = id ? campaignApi.update(id, input) : campaignApi.create(input);

        request.then(function () {
            campaignModal.hide();
            abp.notify.success(l('CampaignSuccessfullySaved'));
            loadListAsync();
        });
    });

    // --- Row actions ---

    var tableBody = document.getElementById('campaignsTableBody');

    tableBody.addEventListener('click', function (e) {
        var editButton = e.target.closest('.action-edit');
        if (editButton) {
            campaignApi.get(editButton.getAttribute('data-id')).then(openEditModal);
            return;
        }

        var toggleButton = e.target.closest('.action-toggle-active');
        if (toggleButton) {
            var id = toggleButton.getAttribute('data-id');
            var campaign = campaignsById[id];
            var request = campaign.isActive ? campaignApi.deactivate(id) : campaignApi.activate(id);
            request.then(function () {
                loadListAsync();
            });
            return;
        }

        var deleteButton = e.target.closest('.action-delete');
        if (deleteButton) {
            var deleteId = deleteButton.getAttribute('data-id');
            abp.message.confirm(l('AreYouSureToDeleteCampaign')).then(function (confirmed) {
                if (confirmed) {
                    campaignApi['delete'](deleteId).then(function () {
                        abp.notify.success(l('SuccessfullyDeleted'));
                        loadListAsync();
                    });
                }
            });
        }
    });
})();
