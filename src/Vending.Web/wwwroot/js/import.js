// Импорт торговых автоматов: проверка файла и загрузка после успешной проверки
(function () {
    const fileInput = document.getElementById('importFile');
    const btnCheck = document.getElementById('btnCheck');
    const btnUpload = document.getElementById('btnUpload');
    const result = document.getElementById('importResult');
    if (!fileInput) return;

    async function send(commit) {
        const file = fileInput.files[0];
        if (!file) { show({ success: false, message: 'Файл не выбран.', errors: [] }); return; }
        const fd = new FormData();
        fd.append('file', file);
        result.innerHTML = '<div class="text-muted small">Обработка файла...</div>';
        try {
            const resp = await fetch('/Machines/Import?commit=' + commit, { method: 'POST', body: fd });
            const r = await resp.json();
            show(r);
            if (r.success && commit) setTimeout(() => location.reload(), 1200);
        } catch (e) {
            show({ success: false, message: 'Ошибка соединения с сервером: ' + e, errors: [] });
        }
    }

    function show(r) {
        btnUpload.disabled = !r.success;
        if (r.success) {
            result.innerHTML = '<div class="alert alert-success py-2 small mb-0" id="importOk">' +
                '<strong>Проверка пройдена.</strong> ' + (r.message || '') +
                '<div class="mt-1">Строк в файле: ' + r.totalRows + ', корректных: ' + r.validRows + '</div></div>';
            return;
        }
        let html = '<div class="alert alert-danger py-2 small mb-0" id="importErrors"><strong>' + (r.message || 'Ошибка') + '</strong>';
        if (r.errors && r.errors.length) {
            html += '<table class="table table-sm table-danger mt-2 mb-0"><thead><tr><th>Строка</th><th>Поле</th><th>Сообщение</th></tr></thead><tbody>';
            for (const e of r.errors) html += '<tr><td>' + e.row + '</td><td>' + e.field + '</td><td>' + e.message + '</td></tr>';
            html += '</tbody></table>';
        }
        html += '</div>';
        result.innerHTML = html;
    }

    btnCheck.addEventListener('click', () => send(false));
    btnUpload.addEventListener('click', () => send(true));
    fileInput.addEventListener('change', () => { btnUpload.disabled = true; result.innerHTML = ''; });
})();
