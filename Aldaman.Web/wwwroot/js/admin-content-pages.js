document.addEventListener('DOMContentLoaded', function () {
    const container = document.getElementById('selectedContentGroupsContainer');
    const modalEl = document.getElementById('addContentGroupModal');
    const modalSelect = document.getElementById('modalContentGroupSelect');
    const modalDropdown = document.getElementById('modalContentGroupDropdown');
    const modalDropdownBtn = document.getElementById('modalContentGroupDropdownBtn');
    const modalBtnConfirm = document.getElementById('modalBtnConfirmAddGroup');

    if (!container) return;

    function escapeHtml(text) {
        const div = document.createElement('div');
        div.textContent = text ?? '';
        return div.innerHTML;
    }

    function getSelectedIds() {
        return Array.from(container.querySelectorAll('.content-group-row input[name="ContentGroupIds"]'))
            .map(input => input.value?.toLowerCase())
            .filter(Boolean);
    }

    function updateEmptyState() {
        const rows = container.querySelectorAll('.content-group-row');
        const emptyMsg = container.querySelector('.empty-groups-message');
        if (emptyMsg) {
            emptyMsg.classList.toggle('d-none', rows.length > 0);
        }
    }

    function syncAvailableDropdownOptions() {
        if (!modalDropdown) return;
        const selectedIds = new Set(getSelectedIds());
        modalDropdown.querySelectorAll('.modal-group-option').forEach(btn => {
            const val = (btn.getAttribute('data-value') || '').toLowerCase();
            if (!val) return;
            const listItem = btn.closest('li');
            if (listItem) {
                listItem.classList.toggle('d-none', selectedIds.has(val));
            }
        });
    }

    function resetModalSelect() {
        if (!modalSelect) return;
        modalSelect.value = '';
        modalSelect.classList.remove('is-invalid');
        if (modalDropdownBtn) {
            modalDropdownBtn.classList.remove('is-invalid');
            const label = modalDropdownBtn.querySelector('.modal-group-selected-label');
            const placeholder = modalDropdownBtn.getAttribute('data-placeholder') || '';
            if (label) {
                label.innerHTML = `<span class="text-muted">${escapeHtml(placeholder)}</span>`;
            }
        }
        syncAvailableDropdownOptions();
    }

    if (modalEl && modalSelect) {
        modalEl.addEventListener('show.bs.modal', resetModalSelect);

        modalSelect.addEventListener('change', function () {
            if (modalSelect.value) {
                modalSelect.classList.remove('is-invalid');
                if (modalDropdownBtn) {
                    modalDropdownBtn.classList.remove('is-invalid');
                }
            }
        });
    }

    if (modalDropdown && modalSelect && modalDropdownBtn) {
        modalDropdown.addEventListener('click', function (e) {
            const optionBtn = e.target.closest('.modal-group-option');
            if (!optionBtn) return;

            const value = optionBtn.getAttribute('data-value') || '';
            modalSelect.value = value;
            modalSelect.classList.remove('is-invalid');
            modalDropdownBtn.classList.remove('is-invalid');

            const label = modalDropdownBtn.querySelector('.modal-group-selected-label');
            if (!label) return;

            if (!value) {
                const placeholder = modalDropdownBtn.getAttribute('data-placeholder') || '';
                label.innerHTML = `<span class="text-muted">${escapeHtml(placeholder)}</span>`;
                return;
            }

            const selectedOption = modalSelect.options[modalSelect.selectedIndex];
            const groupTitle = selectedOption?.getAttribute('data-title') || '';
            const groupSlug = selectedOption?.getAttribute('data-slug') || '';
            const statusClass = selectedOption?.getAttribute('data-status-class') || 'bg-secondary';
            const statusText = selectedOption?.getAttribute('data-status-text') || '';

            const slugHtml = groupSlug
                ? `<span class="text-muted small font-monospace text-truncate">/${escapeHtml(groupSlug)}</span>`
                : '';

            label.innerHTML = `
                <span class="rounded-circle d-inline-block flex-shrink-0 opacity-50 ${escapeHtml(statusClass)}"
                      style="width: 10px; height: 10px;"
                      title="${escapeHtml(statusText)}"
                      aria-label="${escapeHtml(statusText)}"></span>
                <span class="text-truncate">${escapeHtml(groupTitle)}</span>
                ${slugHtml}
            `;
        });
    }

    if (modalBtnConfirm && modalSelect) {
        modalBtnConfirm.addEventListener('click', function () {
            const selectedOption = modalSelect.options[modalSelect.selectedIndex];
            if (!selectedOption || !selectedOption.value) {
                modalSelect.classList.add('is-invalid');
                if (modalDropdownBtn) {
                    modalDropdownBtn.classList.add('is-invalid');
                    modalDropdownBtn.focus();
                } else {
                    modalSelect.focus();
                }
                return;
            }

            modalSelect.classList.remove('is-invalid');
            if (modalDropdownBtn) {
                modalDropdownBtn.classList.remove('is-invalid');
            }

            const groupId = selectedOption.value;
            const groupTitle = selectedOption.getAttribute('data-title') || selectedOption.text.trim();
            const groupSlug = selectedOption.getAttribute('data-slug') || '';
            const statusClass = selectedOption.getAttribute('data-status-class') || 'bg-secondary';
            const statusText = selectedOption.getAttribute('data-status-text') || '';
            const removeTitle = container.getAttribute('data-remove-title') || 'Remove';

            const selectedIds = new Set(getSelectedIds());
            if (selectedIds.has(groupId.toLowerCase())) {
                return;
            }

            const slugHtml = groupSlug
                ? `<span class="text-muted small font-monospace d-none d-md-inline">/${escapeHtml(groupSlug)}</span>`
                : '';

            const row = document.createElement('div');
            row.className = 'list-group-item d-flex justify-content-between align-items-center content-group-row p-2 mb-1 bg-white border rounded';
            row.innerHTML = `
                <div class="d-flex align-items-center gap-2 text-truncate me-2">
                    <span class="rounded-circle d-inline-block flex-shrink-0 opacity-50 ${escapeHtml(statusClass)}"
                          style="width: 10px; height: 10px;"
                          data-bs-toggle="tooltip"
                          data-bs-placement="top"
                          title="${escapeHtml(statusText)}"
                          aria-label="${escapeHtml(statusText)}"></span>
                    <span class="fw-medium text-dark text-truncate">${escapeHtml(groupTitle)}</span>
                    ${slugHtml}
                </div>
                <div class="d-flex align-items-center gap-1 flex-shrink-0">
                    <input type="hidden" name="ContentGroupIds" value="${escapeHtml(groupId)}" />
                    <button type="button" class="btn btn-outline-danger btn-sm btn-remove-content-group" title="${escapeHtml(removeTitle)}">
                        <i class="bi bi-trash"></i>
                    </button>
                </div>
            `;

            container.appendChild(row);
            updateEmptyState();

            if (typeof bootstrap !== 'undefined' && bootstrap.Tooltip) {
                row.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => new bootstrap.Tooltip(el));
            }

            if (modalEl && typeof bootstrap !== 'undefined' && bootstrap.Modal) {
                const modalInstance = bootstrap.Modal.getInstance(modalEl) || new bootstrap.Modal(modalEl);
                modalInstance.hide();
            }
        });
    }

    container.addEventListener('click', function (e) {
        const btnRemove = e.target.closest('.btn-remove-content-group');
        if (!btnRemove) return;

        const row = btnRemove.closest('.content-group-row');
        if (row) {
            row.remove();
            updateEmptyState();
        }
    });

    updateEmptyState();
});
