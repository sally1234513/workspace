// График работ: перетаскивание заявок между сотрудниками и датами (drag-and-drop)
(function () {
    function toast(message, type) {
        const area = document.getElementById('toastArea');
        if (!area) return;
        const el = document.createElement('div');
        el.className = 'toast show align-items-center text-bg-' + (type || 'warning') + ' border-0';
        el.innerHTML = '<div class="d-flex"><div class="toast-body">' + message + '</div></div>';
        area.appendChild(el);
        setTimeout(() => el.remove(), 4000);
    }

    document.querySelectorAll('.order-card').forEach(function (card) {
        card.addEventListener('dragstart', function (e) {
            e.dataTransfer.setData('text/plain', card.dataset.id);
            card.classList.add('dragging');
        });
        card.addEventListener('dragend', function () { card.classList.remove('dragging'); });
    });

    document.querySelectorAll('.drop-zone').forEach(function (zone) {
        zone.addEventListener('dragover', function (e) { e.preventDefault(); zone.classList.add('drop-hover'); });
        zone.addEventListener('dragleave', function () { zone.classList.remove('drop-hover'); });
        zone.addEventListener('drop', async function (e) {
            e.preventDefault();
            zone.classList.remove('drop-hover');
            const id = parseInt(e.dataTransfer.getData('text/plain'));
            const engineerId = zone.dataset.engineer ? parseInt(zone.dataset.engineer) : null;
            const date = zone.dataset.date || null;
            const resp = await fetch('/Schedule/Assign', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ workOrderId: id, engineerId: engineerId, date: date })
            });
            const r = await resp.json();
            (r.warnings || []).forEach(w => toast(w, r.ok ? 'warning' : 'danger'));
            if (r.ok && !(r.warnings && r.warnings.length)) toast('Заявка переназначена', 'success');
            setTimeout(() => location.reload(), 900);
        });
    });
})();
