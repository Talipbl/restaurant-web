function reindexRecipeItems() {
    var rows = document.querySelectorAll('#recipeItemsBody .recipe-item-row');
    rows.forEach(function (row, index) {
        var ingredientEl = row.querySelector('.item-ingredient, [name$=".IngredientId"]');
        var quantityEl = row.querySelector('.item-quantity, [name$=".Quantity"]');
        var unitEl = row.querySelector('.item-unit, [name$=".UnitCode"]');
        var notesEl = row.querySelector('.item-notes, [name$=".Notes"]');

        if (ingredientEl) ingredientEl.setAttribute('name', 'Items[' + index + '].IngredientId');
        if (quantityEl) quantityEl.setAttribute('name', 'Items[' + index + '].Quantity');
        if (unitEl) unitEl.setAttribute('name', 'Items[' + index + '].UnitCode');
        if (notesEl) notesEl.setAttribute('name', 'Items[' + index + '].Notes');
    });
}

function wireRemoveButtons() {
    document.querySelectorAll('.remove-item-row').forEach(function (btn) {
        btn.onclick = function () {
            var rows = document.querySelectorAll('#recipeItemsBody .recipe-item-row');
            if (rows.length <= 1) {
                return;
            }
            btn.closest('tr').remove();
            reindexRecipeItems();
        };
    });
}

function wireIngredientChange() {
    document.querySelectorAll('#recipeItemsBody .recipe-item-row').forEach(function (row) {
        var select = row.querySelector('[name$=".IngredientId"]');
        var unitSelect = row.querySelector('[name$=".UnitCode"]');
        if (select && unitSelect && !select.dataset.wired) {
            select.dataset.wired = 'true';
            select.addEventListener('change', function () {
                var option = select.options[select.selectedIndex];
                var baseUnit = option ? option.getAttribute('data-base-unit') : null;
                if (baseUnit) {
                    unitSelect.value = baseUnit;
                }
            });
        }
    });
}

document.getElementById('addItemRow').addEventListener('click', function () {
    var template = document.getElementById('recipeItemRowTemplate');
    var clone = template.content.cloneNode(true);
    document.getElementById('recipeItemsBody').appendChild(clone);
    reindexRecipeItems();
    wireRemoveButtons();
    wireIngredientChange();
});

reindexRecipeItems();
wireRemoveButtons();
wireIngredientChange();

(function () {
    var form = document.getElementById('recipeEditForm');
    if (!form) {
        return;
    }

    form.addEventListener('submit', function (e) {
        e.preventDefault();

        var submitButton = form.querySelector('button[type="submit"]');
        if (submitButton) {
            submitButton.disabled = true;
        }

        var params = new URLSearchParams();
        new FormData(form).forEach(function (value, key) {
            params.append(key, value);
        });

        var ajaxPromise = abp.ajax({
            url: form.action,
            type: 'POST',
            dataType: 'text',
            contentType: 'application/x-www-form-urlencoded; charset=UTF-8',
            data: params.toString(),
            abpHandleError: false
        });

        ajaxPromise.then(function (responseText) {
            var jqXHR = ajaxPromise.jqXHR;
            var validationFailed = jqXHR && jqXHR.getResponseHeader('X-Validation-Failed') === 'true';

            if (validationFailed) {
                // Server re-rendered this same page with validation errors and the
                // entered values preserved; swap the whole document to show it,
                // since we can't easily re-run Razor server-side rendering client-side.
                document.open();
                document.write(responseText);
                document.close();
            } else {
                window.location.href = abp.appPath + 'Recipes';
            }
        }).catch(function (error) {
            if (submitButton) {
                submitButton.disabled = false;
            }
            abp.message.error((error && error.message) || 'Beklenmeyen bir hata oluştu.');
        });
    });
})();
