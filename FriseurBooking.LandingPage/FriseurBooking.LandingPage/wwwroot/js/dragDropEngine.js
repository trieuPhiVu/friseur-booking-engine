// dragDropEngine.js — Ticket 02a (Pointer Events engine) + 02b (snap & throttle).
// Bắt pointerdown/move/up/cancel bằng EVENT DELEGATION trên document -> 1 listener sống sót
// qua mọi re-render của Blazor (SignalR đẩy lại danh sách). Tạo ghost bay theo tay, quy đổi
// toạ độ -> (cột thợ, block 30') NGAY TRÊN CLIENT, và CHỈ gọi .NET khi ô snap đổi -> không nghẽn SignalR.

const DRAG_THRESHOLD = 6;   // px phải rê quá ngưỡng mới coi là KÉO -> giữ tap mở popup không bị nuốt

let _dotnet = null;         // DotNetObjectReference tới SchedulerCoordinator
let _gridEl = null;         // vùng vẽ ca (div[data-grid-area])
let _gridSelector = null;   // giữ để re-query nếu Blazor thay DOM
let _blockHeight = 64;      // fallback; giá trị THẬT đọc từ data-* ở init()
let _totalBlocks = 20;
let _lastKey = null;        // "staffIndex:block" đã báo về .NET gần nhất (throttle theo ô)
let _drag = null;           // trạng thái phiên kéo hiện tại (null = không kéo)
let _tap = null;            // (10A) theo dõi 1 lần CHẠM ô trống để phân biệt tap tạo walk-in vs cuộn/rê

export function init(dotnetRef, gridSelector) {
    _dotnet = dotnetRef;
    _gridSelector = gridSelector;
    _gridEl = document.querySelector(gridSelector);
    _lastKey = null;
    if (_gridEl) {
        // Đọc động -> đổi BlockHeightPx/TotalBlocks bên C# là JS tự khớp, không sửa 2 nơi.
        _blockHeight = parseFloat(_gridEl.dataset.blockHeight) || _blockHeight;
        _totalBlocks = parseInt(_gridEl.dataset.totalBlocks, 10) || _totalBlocks;
    }
    document.addEventListener('pointerdown', _onDown);
}

export function dispose() {
    document.removeEventListener('pointerdown', _onDown);
    _teardown();
    _disarmEmptyTap();   // (10A) gỡ listener tap ô trống nếu còn treo
    _dotnet = null; _gridEl = null; _gridSelector = null; _lastKey = null;
}

// ---------- Pointer lifecycle ----------

function _onDown(e) {
    if (e.pointerType === 'mouse' && e.button !== 0) return;   // chỉ chuột trái / chạm
    const card = e.target.closest('[data-appointment-id][data-draggable]');
    if (!card || _drag) {
        // (10A) Không trúng card -> có thể là CHẠM ô trống để tạo walk-in. Theo dõi để phân biệt tap thật vs cuộn/rê.
        if (!card && !_drag) _armEmptyTap(e);
        return;
    }

    const r = card.getBoundingClientRect();
    _drag = {
        id: card.dataset.appointmentId, pointerId: e.pointerId, card,
        startX: e.clientX, startY: e.clientY,
        grabDX: e.clientX - r.left, grabDY: e.clientY - r.top,   // điểm cầm trên thẻ
        w: r.width, h: r.height, left: r.left, top: r.top,
        ghost: null, dragging: false,
    };
    // Nghe trên window -> sống sót cả khi card bị Blazor vẽ lại giữa chừng.
    window.addEventListener('pointermove', _onMove);
    window.addEventListener('pointerup', _onUp);
    window.addEventListener('pointercancel', _onCancel);
}

function _onMove(e) {
    if (!_drag || e.pointerId !== _drag.pointerId) return;

    // Chưa vượt ngưỡng -> chưa phải kéo (để tap còn mở popup).
    if (!_drag.dragging) {
        if (Math.hypot(e.clientX - _drag.startX, e.clientY - _drag.startY) < DRAG_THRESHOLD) return;
        _beginDrag(e);
    }

    // Ghost bám tay theo điểm cầm (grab offset) -> cảm giác tự nhiên, không nhảy về góc.
    _drag.ghost.style.transform = `translate(${e.clientX - _drag.grabDX}px,${e.clientY - _drag.grabDY}px)`;

    // Snap theo VỊ TRÍ NGÓN (finger) -> preview outline khớp ô đang trỏ (single source, khớp test 02b).
    _snap(e.clientX, e.clientY);
}

function _beginDrag(e) {
    _drag.dragging = true;

    const g = _drag.card.cloneNode(true);
    // RỦI RO: ghost PHẢI pointer-events:none để elementFromPoint XUYÊN QUA (nếu không luôn trúng ghost).
    Object.assign(g.style, {
        position: 'fixed', left: '0', top: '0', margin: '0',
        width: _drag.w + 'px', height: _drag.h + 'px',
        zIndex: '9999', pointerEvents: 'none', opacity: '0.9', transition: 'none',
        transform: `translate(${_drag.left}px,${_drag.top}px)`,
        boxShadow: '0 10px 30px rgba(45,54,46,.25)',
    });
    document.body.appendChild(g);
    _drag.ghost = g;

    try { _drag.card.setPointerCapture?.(e.pointerId); } catch { /* Safari đôi khi ném -> bỏ qua */ }
    _dotnet.invokeMethodAsync('OnDragStart', _drag.id);   // .NET tra DTO -> BeginDrag
}

function _onUp(e) {
    if (!_drag || e.pointerId !== _drag.pointerId) return;
    const wasDragging = _drag.dragging, key = _lastKey, id = _drag.id;
    _teardown();

    if (!wasDragging) return;               // chỉ là tap -> để @onclick mở popup, KHÔNG can thiệp
    _suppressNextClick();                   // đã kéo -> chặn click tổng hợp mở popup nhầm

    if (key !== null) {
        const [si, bl] = key.split(':').map(Number);
        _dotnet.invokeMethodAsync('OnDrop', id, si, bl);        // thả trúng lưới -> .NET xử lý (02d ghi DB)
    } else {
        _dotnet.invokeMethodAsync('OnPreviewCleared');          // thả NGOÀI lưới -> dọn, state không đổi
    }
}

function _onCancel(e) {
    if (!_drag || e.pointerId !== _drag.pointerId) return;      // cuộc gọi đến / gesture gián đoạn
    const wasDragging = _drag.dragging;
    _teardown();
    if (wasDragging) _dotnet.invokeMethodAsync('OnPreviewCleared');
}

// ---------- Chạm ô trống -> tạo walk-in (10A) ----------

// Chỉ theo dõi tap khi pointerdown rơi TRONG 1 cột thợ ([data-staff-index]) và KHÔNG trúng card.
function _armEmptyTap(e) {
    const colAtDown = e.target.closest('[data-staff-index]');
    if (!colAtDown) return;   // chạm ngoài vùng cột thợ (nhãn giờ, mép...) -> bỏ
    _tap = { pointerId: e.pointerId, startX: e.clientX, startY: e.clientY };
    window.addEventListener('pointerup', _onTapUp);
    window.addEventListener('pointercancel', _onTapCancel);
}

function _disarmEmptyTap() {
    window.removeEventListener('pointerup', _onTapUp);
    window.removeEventListener('pointercancel', _onTapCancel);
    _tap = null;
}

function _onTapUp(e) {
    if (!_tap || e.pointerId !== _tap.pointerId) return;
    const moved = Math.hypot(e.clientX - _tap.startX, e.clientY - _tap.startY);
    _disarmEmptyTap();
    if (moved >= DRAG_THRESHOLD) return;   // rê/cuộn quá ngưỡng -> KHÔNG coi là tap tạo ca
    _emitEmptyTap(e.clientX, e.clientY);
}

function _onTapCancel(e) {
    if (_tap && e.pointerId === _tap.pointerId) _disarmEmptyTap();
}

// Quy toạ độ chạm -> (staffIndex, Y trong lưới) + mép/bề ngang cột (neo popover). Mirror _snap để dùng chung hệ toạ độ.
function _emitEmptyTap(clientX, clientY) {
    if (!_dotnet) return;
    if (!_gridEl || !_gridEl.isConnected) {
        _gridEl = _gridSelector ? document.querySelector(_gridSelector) : null;
        if (!_gridEl) return;
    }

    const rect = _gridEl.getBoundingClientRect();
    const relY = clientY - rect.top;                       // CÙNG hệ viewport -> KHÔNG cộng scrollY
    if (relY < 0 || relY >= rect.height) return;           // ngoài dải giờ mở cửa

    const col = document.elementFromPoint(clientX, clientY)?.closest('[data-staff-index]');
    if (!col) return;
    const staffIndex = Number.parseInt(col.dataset.staffIndex, 10);
    if (!Number.isInteger(staffIndex)) return;

    // Neo popover cạnh cột: mép trái + bề ngang cột TÍNH TỪ vùng lưới (không phải viewport).
    const colRect = col.getBoundingClientRect();
    _dotnet.invokeMethodAsync('OnEmptySlotClick', staffIndex, relY, colRect.left - rect.left, colRect.width);
}

// ---------- Snap + throttle (logic 02b) ----------

function _snap(clientX, clientY) {
    if (!Number.isFinite(clientX) || !Number.isFinite(clientY)) return;
    // Blazor có thể thay DOM lưới -> re-query nếu tham chiếu cũ đã rời cây.
    if (!_gridEl || !_gridEl.isConnected) {
        _gridEl = _gridSelector ? document.querySelector(_gridSelector) : null;
        if (!_gridEl) return;
    }

    const rect = _gridEl.getBoundingClientRect();
    // RỦI RO offset: rect & clientY CÙNG hệ viewport -> KHÔNG cộng window.scrollY (cộng là lệch cả trang).
    const relY = clientY - rect.top;
    if (relY < 0 || relY >= rect.height) return _clearPreview();   // '>=' chặn mép dưới (19:00)

    // Floor + chia thẳng _blockHeight (lũy thừa 2) -> khỏi lệch giáp ranh, khớp ô đang trỏ.
    const block = Math.floor(relY / _blockHeight);
    if (block < 0 || block >= _totalBlocks) return _clearPreview();

    // Cột flex CO GIÃN -> elementFromPoint tìm cột (ghost pointer-events:none nên xuyên qua được).
    const col = document.elementFromPoint(clientX, clientY)?.closest('[data-staff-index]');
    if (!col) return _clearPreview();
    const staffIndex = Number.parseInt(col.dataset.staffIndex, 10);
    if (!Number.isInteger(staffIndex)) return _clearPreview();

    const key = staffIndex + ':' + block;
    if (key === _lastKey) return;          // THROTTLE: chỉ bắn .NET khi (cột, block) đổi
    _lastKey = key;
    _dotnet.invokeMethodAsync('OnPreviewMoved', staffIndex, block);
}

function _clearPreview() {
    if (_lastKey === null || !_dotnet) return;
    _lastKey = null;
    _dotnet.invokeMethodAsync('OnPreviewCleared');
}

// ---------- Helpers ----------

function _teardown() {
    window.removeEventListener('pointermove', _onMove);
    window.removeEventListener('pointerup', _onUp);
    window.removeEventListener('pointercancel', _onCancel);
    if (_drag) {
        _drag.ghost?.remove();     // dọn ghost, không kẹt DOM (kể cả pointercancel)
        try { _drag.card.releasePointerCapture?.(_drag.pointerId); } catch { /* noop */ }
    }
    _drag = null;
    _lastKey = null;
}

// Sau khi kéo, trình duyệt vẫn phát 1 'click' tổng hợp -> nuốt đúng 1 lần để không mở popup nhầm.
function _suppressNextClick() {
    const h = ev => { ev.stopPropagation(); ev.preventDefault(); };
    document.addEventListener('click', h, { capture: true, once: true });
    setTimeout(() => document.removeEventListener('click', h, { capture: true }), 350);
}