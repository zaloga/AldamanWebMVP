document.addEventListener('DOMContentLoaded', function () {
    // Handler for placement location checkboxes -> enable/disable per-location Order input
    const placementsContainer = document.getElementById('placements-container');
    if (placementsContainer) {
        placementsContainer.querySelectorAll('.placement-row').forEach(function (row) {
            const checkbox = row.querySelector('.placement-checkbox');
            const orderInput = row.querySelector('.placement-order-input');
            const decBtn = row.querySelector('.btn-placement-order-dec');
            const incBtn = row.querySelector('.btn-placement-order-inc');

            function syncDisabledState() {
                const isDisabled = !checkbox.checked;
                orderInput.disabled = isDisabled;
                if (decBtn) decBtn.disabled = isDisabled;
                if (incBtn) incBtn.disabled = isDisabled;
            }

            if (checkbox && orderInput) {
                syncDisabledState();
                checkbox.addEventListener('change', syncDisabledState);
            }

            if (decBtn && orderInput) {
                decBtn.addEventListener('click', function () {
                    if (orderInput.disabled) return;
                    orderInput.stepDown();
                    orderInput.dispatchEvent(new Event('change', { bubbles: true }));
                });
            }

            if (incBtn && orderInput) {
                incBtn.addEventListener('click', function () {
                    if (orderInput.disabled) return;
                    orderInput.stepUp();
                    orderInput.dispatchEvent(new Event('change', { bubbles: true }));
                });
            }
        });
    }

    // Handler for Unified Content selector in Content Groups

    const container = document.getElementById('selectedItemsContainer');
    const modalEl = document.getElementById('addExistingContentModal');
    const modalContentSelect = document.getElementById('modalContentSelect');
    const modalContentDropdown = document.getElementById('modalContentDropdown');
    const modalContentDropdownBtn = document.getElementById('modalContentDropdownBtn');
    const modalBtnConfirmAdd = document.getElementById('modalBtnConfirmAdd');

    if (!container) return;

    function getSelectedIds() {
        return Array.from(container.querySelectorAll('.content-group-item-row'))
            .map(r => r.querySelector('.item-id-input')?.value?.toLowerCase())
            .filter(Boolean);
    }

    function updateIndicesAndOrders() {
        const rows = container.querySelectorAll('.content-group-item-row');
        rows.forEach((row, index) => {
            const idInput = row.querySelector('.item-id-input');
            const orderInput = row.querySelector('.item-order-input');
            const titleInput = row.querySelector('.item-title-input');
            const slugInput = row.querySelector('.item-slug-input');
            const isPublishedInput = row.querySelector('.item-is-published-input');
            const isDeletedInput = row.querySelector('.item-is-deleted-input');

            if (idInput) idInput.name = `SelectedItems[${index}].Id`;
            if (titleInput) titleInput.name = `SelectedItems[${index}].Title`;
            if (slugInput) slugInput.name = `SelectedItems[${index}].Slug`;
            if (isPublishedInput) isPublishedInput.name = `SelectedItems[${index}].IsPublished`;
            if (isDeletedInput) isDeletedInput.name = `SelectedItems[${index}].IsDeleted`;
            if (orderInput) {
                orderInput.name = `SelectedItems[${index}].Order`;
                orderInput.value = index;
            }

            // Update badge order display
            const orderBadge = row.querySelector('.order-badge');
            if (orderBadge) {
                orderBadge.textContent = (index + 1).toString();
            }

            // Disable / Enable Move Buttons
            const btnUp = row.querySelector('.btn-move-up');
            const btnDown = row.querySelector('.btn-move-down');
            if (btnUp) btnUp.disabled = (index === 0);
            if (btnDown) btnDown.disabled = (index === rows.length - 1);
        });

        const emptyMsg = container.querySelector('.empty-items-message');
        if (emptyMsg) {
            if (rows.length === 0) {
                emptyMsg.classList.remove('d-none');
            } else {
                emptyMsg.classList.add('d-none');
            }
        }
    }

    function resetModalSelect() {
        if (!modalContentSelect) return;
        modalContentSelect.value = '';
        modalContentSelect.classList.remove('is-invalid');
        if (modalContentDropdownBtn) {
            modalContentDropdownBtn.classList.remove('is-invalid');
            const label = modalContentDropdownBtn.querySelector('.modal-content-selected-label');
            const placeholder = modalContentDropdownBtn.getAttribute('data-placeholder') || '';
            if (label) {
                label.innerHTML = `<span class="text-muted">${placeholder}</span>`;
            }
        }
    }

    // Reset select state when modal opens
    if (modalEl && modalContentSelect) {
        modalEl.addEventListener('show.bs.modal', function () {
            resetModalSelect();
        });

        modalContentSelect.addEventListener('change', function () {
            if (modalContentSelect.value) {
                modalContentSelect.classList.remove('is-invalid');
                if (modalContentDropdownBtn) {
                    modalContentDropdownBtn.classList.remove('is-invalid');
                }
            }
        });
    }

    if (modalContentDropdown && modalContentSelect && modalContentDropdownBtn) {
        modalContentDropdown.addEventListener('click', function (e) {
            const optionBtn = e.target.closest('.modal-content-option');
            if (!optionBtn) return;

            const value = optionBtn.getAttribute('data-value') || '';
            modalContentSelect.value = value;
            modalContentSelect.classList.remove('is-invalid');
            modalContentDropdownBtn.classList.remove('is-invalid');

            const label = modalContentDropdownBtn.querySelector('.modal-content-selected-label');
            if (!label) return;

            if (!value) {
                const placeholder = modalContentDropdownBtn.getAttribute('data-placeholder') || '';
                label.innerHTML = `<span class="text-muted">${placeholder}</span>`;
                return;
            }

            const selectedOption = modalContentSelect.options[modalContentSelect.selectedIndex];
            const itemTitle = selectedOption?.getAttribute('data-title') || '';
            const itemSlug = selectedOption?.getAttribute('data-slug') || '';
            const statusClass = selectedOption?.getAttribute('data-status-class') || 'bg-secondary';
            const statusText = selectedOption?.getAttribute('data-status-text') || '';

            label.innerHTML = `
                <span class="rounded-circle d-inline-block flex-shrink-0 opacity-50 ${statusClass}"
                      style="width: 10px; height: 10px;"
                      title="${statusText}"
                      aria-label="${statusText}"></span>
                <span class="text-truncate">${itemTitle}</span>
                <span class="text-muted small font-monospace text-truncate">(${itemSlug})</span>
            `;
        });
    }

    // Confirm adding item from modal
    if (modalBtnConfirmAdd && modalContentSelect) {
        modalBtnConfirmAdd.addEventListener('click', function () {
            const selectedOption = modalContentSelect.options[modalContentSelect.selectedIndex];
            if (!selectedOption || !selectedOption.value) {
                modalContentSelect.classList.add('is-invalid');
                if (modalContentDropdownBtn) {
                    modalContentDropdownBtn.classList.add('is-invalid');
                    modalContentDropdownBtn.focus();
                } else {
                    modalContentSelect.focus();
                }
                return;
            }

            modalContentSelect.classList.remove('is-invalid');
            if (modalContentDropdownBtn) {
                modalContentDropdownBtn.classList.remove('is-invalid');
            }

            const itemId = selectedOption.value;
            const itemTitle = selectedOption.getAttribute('data-title') || selectedOption.text.trim();
            const itemSlug = selectedOption.getAttribute('data-slug') || '';
            const itemIsPublished = selectedOption.getAttribute('data-is-published') || 'false';
            const itemIsDeleted = selectedOption.getAttribute('data-is-deleted') || 'false';
            const statusClass = selectedOption.getAttribute('data-status-class') || 'bg-secondary';
            const statusText = selectedOption.getAttribute('data-status-text') || '';
            const orderTitle = container.getAttribute('data-order-title') || '';

            // Check if already in list
            const selectedIds = new Set(getSelectedIds());
            if (selectedIds.has(itemId.toLowerCase())) {
                if (typeof Swal !== 'undefined') {
                    Swal.fire({
                        icon: 'info',
                        title: itemTitle,
                        text: 'Položka je již přidána.',
                        confirmButtonColor: '#3085d6'
                    });
                } else {
                    alert('Položka je již přidána.');
                }
                return;
            }

            const row = document.createElement('div');
            row.className = 'list-group-item d-flex justify-content-between align-items-center content-group-item-row p-2 mb-1 bg-white border rounded';
            row.innerHTML = `
                <div class="d-flex align-items-center gap-2 text-truncate me-2">
                    <span class="rounded-circle d-inline-block flex-shrink-0 opacity-50 ${statusClass}"
                          style="width: 10px; height: 10px;"
                          data-bs-toggle="tooltip"
                          data-bs-placement="top"
                          title="${statusText}"
                          aria-label="${statusText}"></span>
                    <span class="badge fw-medium text-body border border-secondary opacity-50 user-select-none order-badge"
                          style="cursor: default; min-width: 1.5rem;"
                          data-bs-toggle="tooltip"
                          data-bs-placement="top"
                          title="${orderTitle}"
                          aria-label="${orderTitle}">1</span>
                    <span class="fw-medium text-dark text-truncate">${itemTitle}</span>
                    <span class="text-muted small font-monospace d-none d-md-inline">/${itemSlug}</span>
                </div>
                <div class="d-flex align-items-center gap-1 flex-shrink-0">
                    <input type="hidden" class="item-id-input" value="${itemId}" />
                    <input type="hidden" class="item-title-input" value="${itemTitle}" />
                    <input type="hidden" class="item-slug-input" value="${itemSlug}" />
                    <input type="hidden" class="item-order-input" value="0" />
                    <input type="hidden" class="item-is-published-input" value="${itemIsPublished}" />
                    <input type="hidden" class="item-is-deleted-input" value="${itemIsDeleted}" />
                    <button type="button" class="btn btn-outline-secondary btn-sm btn-move-up" title="Move Up">
                        <i class="bi bi-arrow-up"></i>
                    </button>
                    <button type="button" class="btn btn-outline-secondary btn-sm btn-move-down" title="Move Down">
                        <i class="bi bi-arrow-down"></i>
                    </button>
                    <button type="button" class="btn btn-outline-danger btn-sm btn-remove-item" title="Remove">
                        <i class="bi bi-trash"></i>
                    </button>
                </div>
            `;

            container.appendChild(row);
            updateIndicesAndOrders();

            if (typeof bootstrap !== 'undefined' && bootstrap.Tooltip) {
                row.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => new bootstrap.Tooltip(el));
            }

            // Close modal
            if (modalEl && typeof bootstrap !== 'undefined' && bootstrap.Modal) {
                const modalInstance = bootstrap.Modal.getInstance(modalEl) || new bootstrap.Modal(modalEl);
                modalInstance.hide();
            }
        });
    }

    // Event delegation for list item buttons (remove, up, down)
    container.addEventListener('click', function (e) {
        const btnRemove = e.target.closest('.btn-remove-item');
        if (btnRemove) {
            const row = btnRemove.closest('.content-group-item-row');
            if (row) {
                row.remove();
                updateIndicesAndOrders();
            }
            return;
        }

        const btnUp = e.target.closest('.btn-move-up');
        if (btnUp) {
            const row = btnUp.closest('.content-group-item-row');
            const prev = row ? row.previousElementSibling : null;
            if (row && prev && prev.classList.contains('content-group-item-row')) {
                container.insertBefore(row, prev);
                updateIndicesAndOrders();
            }
            return;
        }

        const btnDown = e.target.closest('.btn-move-down');
        if (btnDown) {
            const row = btnDown.closest('.content-group-item-row');
            const next = row ? row.nextElementSibling : null;
            if (row && next && next.classList.contains('content-group-item-row')) {
                container.insertBefore(next, row);
                updateIndicesAndOrders();
            }
            return;
        }
    });

    // Initialize state on load
    updateIndicesAndOrders();
});
