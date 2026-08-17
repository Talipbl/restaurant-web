(function () {
    'use strict';

    var l = abp.localization.getResource('Product');

    var modifierGroupApi = restaurant.products.controllers.modifierGroup;

    var canCreate = abp.auth.isGranted('Product.Products.Create');
    var canUpdate = abp.auth.isGranted('Product.Products.Update');
    var canDelete = abp.auth.isGranted('Product.Products.Delete');

    var newModifierGroupButton = document.getElementById('newModifierGroupButton');
    if (newModifierGroupButton && !canCreate) {
        newModifierGroupButton.style.display = 'none';
    }

    var selectionTypeLabels = {
        1: l('SelectionTypeSingle'),
        2: l('SelectionTypeMulti')
    };

    var modifierGroupModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('modifierGroupModal'));
    var optionRowTemplate = document.getElementById('optionRowTemplate');
    var deltaRowTemplate = document.getElementById('deltaRowTemplate');
    var optionsContainer = document.getElementById('optionsContainer');

    var groupsById = {};

    // --- List rendering ---

    function loadListAsync() {
        return modifierGroupApi.getList().then(function (groups) {
            groupsById = {};
            groups.forEach(function (g) { groupsById[g.id] = g; });
            renderTable(groups);
        });
    }

    function renderTable(groups) {
        var tbody = document.getElementById('modifierGroupsTableBody');
        tbody.innerHTML = '';

        document.getElementById('NoModifierGroupsMessage').classList.toggle('d-none', groups.length > 0);

        groups.forEach(function (group) {
            var tr = document.createElement('tr');

            var statusBadge = group.isActive
                ? '<span class="badge bg-success">' + l('Active') + '</span>'
                : '<span class="badge bg-secondary">' + l('Passive') + '</span>';

            var actions = [];
            if (canUpdate) {
                actions.push('<button type="button" class="btn btn-sm btn-outline-primary action-edit" data-id="' + group.id + '" title="' + l('Edit') + '"><i class="fa fa-pen"></i></button>');
                actions.push('<button type="button" class="btn btn-sm btn-outline-secondary action-toggle-active" data-id="' + group.id + '" title="' + (group.isActive ? l('Deactivate') : l('Activate')) + '"><i class="fa fa-power-off"></i></button>');
            }
            if (canDelete) {
                actions.push('<button type="button" class="btn btn-sm btn-outline-danger action-delete" data-id="' + group.id + '" title="' + l('Delete') + '"><i class="fa fa-trash"></i></button>');
            }

            tr.innerHTML =
                '<td>' + group.name + '</td>' +
                '<td>' + group.code + '</td>' +
                '<td>' + (group.isRequired ? l('Required') : l('Optional')) + '</td>' +
                '<td>' + (selectionTypeLabels[group.selectionType] || group.selectionType) + '</td>' +
                '<td>' + group.options.length + '</td>' +
                '<td>' + statusBadge + '</td>' +
                '<td><div class="d-flex gap-1">' + actions.join('') + '</div></td>';

            tbody.appendChild(tr);
        });
    }

    loadListAsync();

    // --- Option/delta row builders ---

    function createDeltaRow(delta) {
        var node = deltaRowTemplate.content.cloneNode(true).firstElementChild;

        if (delta) {
            node.querySelector('.delta-ingredient').value = delta.ingredientDefinitionId;
            node.querySelector('.delta-quantity').value = delta.deltaQuantity;
            node.querySelector('.delta-unit-code').value = delta.unitCode || '';
        }

        return node;
    }

    function createOptionRow(option) {
        var node = optionRowTemplate.content.cloneNode(true).firstElementChild;

        if (option) {
            node.dataset.optionId = option.id;
            node.querySelector('.option-name').value = option.name;
            node.querySelector('.option-display-order').value = option.displayOrder;

            var branchSettingsButton = node.querySelector('.branch-settings-button');
            branchSettingsButton.disabled = false;
            branchSettingsButton.removeAttribute('title');

            var deltasContainer = node.querySelector('.deltas-container');
            (option.ingredientDeltas || []).forEach(function (delta) {
                deltasContainer.appendChild(createDeltaRow(delta));
            });
        }

        return node;
    }

    document.getElementById('addOptionButton').addEventListener('click', function () {
        optionsContainer.appendChild(createOptionRow(null));
    });

    optionsContainer.addEventListener('click', function (e) {
        var removeOptionButton = e.target.closest('.remove-option-button');
        if (removeOptionButton) {
            removeOptionButton.closest('.option-row').remove();
            return;
        }

        var addDeltaButton = e.target.closest('.add-delta-button');
        if (addDeltaButton) {
            var deltasContainer = addDeltaButton.closest('.option-row').querySelector('.deltas-container');
            deltasContainer.appendChild(createDeltaRow(null));
            return;
        }

        var removeDeltaButton = e.target.closest('.remove-delta-button');
        if (removeDeltaButton) {
            removeDeltaButton.closest('.delta-row').remove();
            return;
        }

        var branchSettingsButton = e.target.closest('.branch-settings-button');
        if (branchSettingsButton && !branchSettingsButton.disabled) {
            var row = branchSettingsButton.closest('.option-row');
            openOptionBranchSettingsModal(row.dataset.optionId, row.querySelector('.option-name').value);
        }
    });

    // --- Create/Edit modal ---

    function resetForm() {
        document.getElementById('modifierGroupForm').reset();
        document.getElementById('ModifierGroup_Id').value = '';
        optionsContainer.innerHTML = '';
    }

    newModifierGroupButton.addEventListener('click', function () {
        resetForm();
        document.getElementById('modifierGroupModalTitle').textContent = l('NewModifierGroup');
        modifierGroupModal.show();
    });

    function openEditModal(group) {
        resetForm();
        document.getElementById('modifierGroupModalTitle').textContent = l('EditModifierGroup');
        document.getElementById('ModifierGroup_Id').value = group.id;
        document.getElementById('ModifierGroup_Name').value = group.name;
        document.getElementById('ModifierGroup_Code').value = group.code;
        document.getElementById('ModifierGroup_DisplayOrder').value = group.displayOrder;
        document.getElementById('ModifierGroup_IsRequired').checked = group.isRequired;
        document.getElementById('ModifierGroup_SelectionType').value = group.selectionType;

        group.options.forEach(function (option) {
            optionsContainer.appendChild(createOptionRow(option));
        });

        modifierGroupModal.show();
    }

    function collectFormInput() {
        var options = Array.prototype.map.call(optionsContainer.querySelectorAll('.option-row'), function (row) {
            var deltas = Array.prototype.map.call(row.querySelectorAll('.delta-row'), function (deltaRow) {
                return {
                    ingredientDefinitionId: deltaRow.querySelector('.delta-ingredient').value,
                    deltaQuantity: parseFloat(deltaRow.querySelector('.delta-quantity').value || '0'),
                    unitCode: deltaRow.querySelector('.delta-unit-code').value
                };
            }).filter(function (d) { return d.ingredientDefinitionId; });

            return {
                id: row.dataset.optionId || null,
                name: row.querySelector('.option-name').value,
                displayOrder: parseInt(row.querySelector('.option-display-order').value || '0', 10),
                ingredientDeltas: deltas
            };
        });

        return {
            name: document.getElementById('ModifierGroup_Name').value,
            code: document.getElementById('ModifierGroup_Code').value,
            isRequired: document.getElementById('ModifierGroup_IsRequired').checked,
            selectionType: parseInt(document.getElementById('ModifierGroup_SelectionType').value, 10),
            displayOrder: parseInt(document.getElementById('ModifierGroup_DisplayOrder').value || '0', 10),
            options: options
        };
    }

    document.getElementById('modifierGroupForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var id = document.getElementById('ModifierGroup_Id').value;
        var input = collectFormInput();

        var request = id ? modifierGroupApi.update(id, input) : modifierGroupApi.create(input);

        request.then(function () {
            modifierGroupModal.hide();
            abp.notify.success(l('ModifierGroupSuccessfullySaved'));
            loadListAsync();
        });
    });

    // --- Row actions ---

    var tableBody = document.getElementById('modifierGroupsTableBody');

    tableBody.addEventListener('click', function (e) {
        var editButton = e.target.closest('.action-edit');
        if (editButton) {
            modifierGroupApi.get(editButton.getAttribute('data-id')).then(openEditModal);
            return;
        }

        var toggleButton = e.target.closest('.action-toggle-active');
        if (toggleButton) {
            var id = toggleButton.getAttribute('data-id');
            var group = groupsById[id];
            var request = group.isActive ? modifierGroupApi.deactivate(id) : modifierGroupApi.activate(id);
            request.then(function () {
                loadListAsync();
            });
            return;
        }

        var deleteButton = e.target.closest('.action-delete');
        if (deleteButton) {
            var deleteId = deleteButton.getAttribute('data-id');
            abp.message.confirm(l('AreYouSureToDeleteModifierGroup')).then(function (confirmed) {
                if (confirmed) {
                    modifierGroupApi['delete'](deleteId).then(function () {
                        abp.notify.success(l('SuccessfullyDeleted'));
                        loadListAsync();
                    });
                }
            });
        }
    });

    // --- Option branch settings sub-modal (bkz. REST-183b - manageVariantPricesModal, Products/Index.js İLE AYNI desen) ---

    var optionBranchSettingsModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('optionBranchSettingsModal'));
    var optionBranchSettingsNewButton = document.getElementById('OptionBranchSettings_NewButton');
    var optionBranchSettingsListView = document.getElementById('OptionBranchSettings_ListView');
    var optionBranchSettingsForm = document.getElementById('OptionBranchSettings_Form');
    var currentBranchSettings = [];

    if (!canUpdate) {
        optionBranchSettingsNewButton.style.display = 'none';
    }

    document.getElementById('optionBranchSettingsModal').addEventListener('hidden.bs.modal', function () {
        modifierGroupModal.show();
    });

    function findBranchSetting(id) {
        return currentBranchSettings.filter(function (s) { return s.id === id; })[0];
    }

    function renderBranchSettingsTable(settings) {
        if (!settings || settings.length === 0) {
            return '<div class="text-muted">' + l('NoBranchSettingsFound') + '</div>';
        }

        var html = '<table class="table table-sm"><thead><tr>' +
            '<th>' + l('Branch') + '</th><th>' + l('AvailableForSale') + '</th><th>' + l('Price') + '</th>' +
            '<th>' + l('Actions') + '</th>' +
            '</tr></thead><tbody>';

        settings.forEach(function (s) {
            html += '<tr data-setting-id="' + s.id + '">';
            html += '<td>' + s.organizationUnitName + '</td>';
            html += '<td>' + (s.isAvailableForSale ? '<span class="badge bg-success">' + l('Active') + '</span>' : '<span class="badge bg-secondary">' + l('Passive') + '</span>') + '</td>';
            html += '<td>' + parseFloat(s.extraCharge).toFixed(2) + '</td>';
            html += '<td><div class="d-flex gap-1">';
            html += '<button type="button" class="btn btn-primary btn-sm branch-setting-action-edit" title="' + l('Edit') + '"><i class="fa fa-edit"></i></button>';
            if (canDelete) {
                html += '<button type="button" class="btn btn-danger btn-sm branch-setting-action-delete" title="' + l('Delete') + '"><i class="fa fa-trash"></i></button>';
            }
            html += '</div></td>';
            html += '</tr>';
        });

        html += '</tbody></table>';
        return html;
    }

    function loadBranchSettingsList(optionId) {
        return modifierGroupApi.getOptionBranchSettings(optionId).then(function (settings) {
            currentBranchSettings = settings;
            document.getElementById('OptionBranchSettings_TableBody').innerHTML = renderBranchSettingsTable(settings);
        });
    }

    function showBranchSettingsListView() {
        optionBranchSettingsForm.hidden = true;
        optionBranchSettingsListView.hidden = false;
    }

    function showBranchSettingsForm(setting) {
        optionBranchSettingsListView.hidden = true;
        optionBranchSettingsForm.hidden = false;

        var isEdit = !!setting;
        document.getElementById('OptionBranchSettings_EditingId').value = isEdit ? setting.id : '';
        document.getElementById('OptionBranchSettings_OrganizationUnitId').value = isEdit ? setting.organizationUnitId : '';
        document.getElementById('OptionBranchSettings_IsAvailableForSale').checked = isEdit ? setting.isAvailableForSale : true;
        document.getElementById('OptionBranchSettings_ExtraCharge').value = isEdit ? setting.extraCharge : '';
    }

    function openOptionBranchSettingsModal(optionId, optionName) {
        document.getElementById('OptionBranchSettings_OptionId').value = optionId;
        document.getElementById('OptionBranchSettingsModal_OptionName').textContent = optionName;
        showBranchSettingsListView();

        modifierGroupModal.hide();
        optionBranchSettingsModal.show();

        loadBranchSettingsList(optionId);
    }

    optionBranchSettingsNewButton.addEventListener('click', function () {
        showBranchSettingsForm(null);
    });

    document.getElementById('OptionBranchSettings_BackButton').addEventListener('click', function () {
        showBranchSettingsListView();
    });

    optionBranchSettingsForm.addEventListener('submit', function (e) {
        e.preventDefault();
        var optionId = document.getElementById('OptionBranchSettings_OptionId').value;

        var dto = {
            organizationUnitId: document.getElementById('OptionBranchSettings_OrganizationUnitId').value,
            isAvailableForSale: document.getElementById('OptionBranchSettings_IsAvailableForSale').checked,
            extraCharge: parseFloat(document.getElementById('OptionBranchSettings_ExtraCharge').value) || 0
        };

        modifierGroupApi.setOptionBranchSetting(optionId, dto).then(function () {
            abp.notify.success(l('BranchSettingSuccessfullySaved'));
            showBranchSettingsListView();
            loadBranchSettingsList(optionId);
        });
    });

    var optionBranchSettingsTableBody = $('#OptionBranchSettings_TableBody');

    optionBranchSettingsTableBody.on('click', '.branch-setting-action-edit', function () {
        var id = $(this).closest('tr').attr('data-setting-id');
        showBranchSettingsForm(findBranchSetting(id));
    });

    optionBranchSettingsTableBody.on('click', '.branch-setting-action-delete', function () {
        var id = $(this).closest('tr').attr('data-setting-id');
        abp.message.confirm(l('AreYouSureToDeleteBranchSetting')).then(function (confirmed) {
            if (confirmed) {
                modifierGroupApi.deleteOptionBranchSetting(id).then(function () {
                    abp.notify.success(l('SuccessfullyDeleted'));
                    loadBranchSettingsList(document.getElementById('OptionBranchSettings_OptionId').value);
                });
            }
        });
    });
})();
