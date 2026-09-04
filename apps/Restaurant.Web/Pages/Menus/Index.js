(function () {
    'use strict';

    var l = abp.localization.getResource('Product');

    var menuApi = restaurant.products.controllers.menu;
    var productApi = restaurant.products.controllers.product;

    var canCreate = abp.auth.isGranted('Product.Products.Create');
    var canUpdate = abp.auth.isGranted('Product.Products.Update');
    var canDelete = abp.auth.isGranted('Product.Products.Delete');

    var newMenuButton = document.getElementById('newMenuButton');
    if (newMenuButton && !canCreate) {
        newMenuButton.style.display = 'none';
    }

    var dayLabels = {
        1: l('Monday'), 2: l('Tuesday'), 4: l('Wednesday'), 8: l('Thursday'),
        16: l('Friday'), 32: l('Saturday'), 64: l('Sunday')
    };

    var menuModal = bootstrap.Modal.getOrCreateInstance(document.getElementById('menuModal'));
    var variantSelect = document.getElementById('Menu_ProductVariantIds');
    var menusById = {};
    var allVariants = [];

    function loadVariantsAsync() {
        return productApi.getLookup().then(function (variants) {
            allVariants = variants;
            variantSelect.innerHTML = variants.map(function (v) {
                return '<option value="' + v.id + '">' + v.name + '</option>';
            }).join('');
        });
    }

    // --- List rendering ---

    function loadListAsync() {
        return menuApi.getList().then(function (menus) {
            menusById = {};
            menus.forEach(function (m) { menusById[m.id] = m; });
            renderTable(menus);
        });
    }

    function formatTime(t) {
        return t ? t.substring(0, 5) : '-';
    }

    function formatDays(bitmask) {
        var parts = [];
        [1, 2, 4, 8, 16, 32, 64].forEach(function (bit) {
            if (bitmask & bit) parts.push(dayLabels[bit]);
        });
        return parts.length === 7 ? l('All') : parts.join(', ');
    }

    function renderTable(menus) {
        var tbody = document.getElementById('menusTableBody');
        tbody.innerHTML = '';

        document.getElementById('NoMenusMessage').classList.toggle('d-none', menus.length > 0);

        menus.forEach(function (menu) {
            var tr = document.createElement('tr');

            var statusBadge = menu.isActive
                ? '<span class="badge bg-success">' + l('Active') + '</span>'
                : '<span class="badge bg-secondary">' + l('Passive') + '</span>';

            var actions = [];
            if (canUpdate) {
                actions.push('<button type="button" class="btn btn-sm btn-outline-primary action-edit" data-id="' + menu.id + '" title="' + l('Edit') + '"><i class="fa fa-pen"></i></button>');
                actions.push('<button type="button" class="btn btn-sm btn-outline-secondary action-toggle-active" data-id="' + menu.id + '" title="' + (menu.isActive ? l('Deactivate') : l('Activate')) + '"><i class="fa fa-power-off"></i></button>');
            }
            if (canDelete) {
                actions.push('<button type="button" class="btn btn-sm btn-outline-danger action-delete" data-id="' + menu.id + '" title="' + l('Delete') + '"><i class="fa fa-trash"></i></button>');
            }

            tr.innerHTML =
                '<td>' + menu.name + '</td>' +
                '<td>' + menu.code + '</td>' +
                '<td>' + formatTime(menu.startTime) + '</td>' +
                '<td>' + formatTime(menu.endTime) + '</td>' +
                '<td>' + formatDays(menu.applicableDays) + '</td>' +
                '<td>' + menu.items.length + '</td>' +
                '<td>' + statusBadge + '</td>' +
                '<td><div class="d-flex gap-1">' + actions.join('') + '</div></td>';

            tbody.appendChild(tr);
        });
    }

    loadVariantsAsync().then(loadListAsync);

    // --- Create/Edit modal ---

    function resetForm() {
        document.getElementById('menuForm').reset();
        document.getElementById('Menu_Id').value = '';
        document.querySelectorAll('.menu-day-checkbox').forEach(function (cb) { cb.checked = true; });
        document.querySelectorAll('.menu-channel-checkbox').forEach(function (cb) { cb.checked = false; });
        document.querySelectorAll('.menu-branch-checkbox').forEach(function (cb) { cb.checked = false; });
        Array.prototype.forEach.call(variantSelect.options, function (o) { o.selected = false; });
    }

    newMenuButton.addEventListener('click', function () {
        resetForm();
        document.getElementById('menuModalTitle').textContent = l('NewMenu');
        menuModal.show();
    });

    function openEditModal(menu) {
        resetForm();
        document.getElementById('menuModalTitle').textContent = l('EditMenu');
        document.getElementById('Menu_Id').value = menu.id;
        document.getElementById('Menu_Name').value = menu.name;
        document.getElementById('Menu_Code').value = menu.code;
        document.getElementById('Menu_DisplayOrder').value = menu.displayOrder;
        document.getElementById('Menu_StartTime').value = menu.startTime ? menu.startTime.substring(0, 5) : '';
        document.getElementById('Menu_EndTime').value = menu.endTime ? menu.endTime.substring(0, 5) : '';

        document.querySelectorAll('.menu-day-checkbox').forEach(function (cb) {
            cb.checked = (menu.applicableDays & parseInt(cb.value, 10)) !== 0;
        });
        document.querySelectorAll('.menu-channel-checkbox').forEach(function (cb) {
            cb.checked = menu.salesChannels.indexOf(parseInt(cb.value, 10)) !== -1;
        });
        document.querySelectorAll('.menu-branch-checkbox').forEach(function (cb) {
            cb.checked = menu.organizationUnitIds.indexOf(cb.value) !== -1;
        });

        var selectedIds = menu.items.map(function (i) { return i.productVariantId; });
        Array.prototype.forEach.call(variantSelect.options, function (o) {
            o.selected = selectedIds.indexOf(o.value) !== -1;
        });

        menuModal.show();
    }

    function collectDaysBitmask() {
        var sum = 0;
        document.querySelectorAll('.menu-day-checkbox:checked').forEach(function (cb) {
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

    function collectFormInput() {
        var startTime = document.getElementById('Menu_StartTime').value;
        var endTime = document.getElementById('Menu_EndTime').value;

        return {
            name: document.getElementById('Menu_Name').value,
            code: document.getElementById('Menu_Code').value,
            displayOrder: parseInt(document.getElementById('Menu_DisplayOrder').value || '0', 10),
            startTime: startTime || null,
            endTime: endTime || null,
            applicableDays: collectDaysBitmask(),
            organizationUnitIds: collectCheckedValues('.menu-branch-checkbox:checked'),
            salesChannels: collectCheckedValues('.menu-channel-checkbox:checked').map(function (v) { return parseInt(v, 10); }),
            productVariantIds: Array.prototype.filter.call(variantSelect.options, function (o) { return o.selected; })
                .map(function (o) { return o.value; })
        };
    }

    document.getElementById('menuForm').addEventListener('submit', function (e) {
        e.preventDefault();

        var id = document.getElementById('Menu_Id').value;
        var input = collectFormInput();

        var request = id ? menuApi.update(id, input) : menuApi.create(input);

        request.then(function () {
            menuModal.hide();
            abp.notify.success(l('MenuSuccessfullySaved'));
            loadListAsync();
        });
    });

    // --- Row actions ---

    var tableBody = document.getElementById('menusTableBody');

    tableBody.addEventListener('click', function (e) {
        var editButton = e.target.closest('.action-edit');
        if (editButton) {
            menuApi.get(editButton.getAttribute('data-id')).then(openEditModal);
            return;
        }

        var toggleButton = e.target.closest('.action-toggle-active');
        if (toggleButton) {
            var id = toggleButton.getAttribute('data-id');
            var menu = menusById[id];
            var request = menu.isActive ? menuApi.deactivate(id) : menuApi.activate(id);
            request.then(function () {
                loadListAsync();
            });
            return;
        }

        var deleteButton = e.target.closest('.action-delete');
        if (deleteButton) {
            var deleteId = deleteButton.getAttribute('data-id');
            abp.message.confirm(l('AreYouSureToDeleteMenu')).then(function (confirmed) {
                if (confirmed) {
                    menuApi['delete'](deleteId).then(function () {
                        abp.notify.success(l('SuccessfullyDeleted'));
                        loadListAsync();
                    });
                }
            });
        }
    });
})();
