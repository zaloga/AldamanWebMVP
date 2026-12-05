document.addEventListener('DOMContentLoaded', function () {
    if (typeof flatpickr === 'undefined') {
        return;
    }

    const inputs = document.querySelectorAll('.js-datetime-picker');
    if (inputs.length === 0) {
        return;
    }

    const currentLang = (document.documentElement.lang || 'cs').toLowerCase();
    const isCzech = currentLang === 'cs';

    const options = {
        enableTime: true,
        dateFormat: 'Y-m-d\\TH:i',
        altInput: true,
        allowInput: true,
        locale: isCzech ? 'cs' : 'default',
        altFormat: isCzech ? 'd.m.Y H:i' : 'm/d/Y h:i K',
        time_24hr: isCzech
    };

    inputs.forEach(function (input) {
        flatpickr(input, options);
    });
});
