// ============================================================================
// CHUÔNG BÁO "DOUBLE DING" CHO MÀN LIVE-DISPATCH (/scheduler)
// ----------------------------------------------------------------------------
// Khi máy KHÁC (hoặc khách đặt online) làm đổi ca, SignalR đẩy tín hiệu về và
// trang gọi window.playDoubleDing() -> phát 2 nốt chuông (La 880Hz + Mi 1320Hz,
// cách nhau quãng 5 nghe "sang tai").
//
// Dựng âm bằng Web Audio API THUẦN, không phụ thuộc file tĩnh. MỖI nốt là tổng
// của 2 oscillator: sóng gốc (fundamental) ngân dài + họa âm lệch 2.76 lần tắt
// nhanh — tỉ lệ phi-điều-hòa của chuông ống thật, cho cái "nẩy" kim loại lúc
// gõ vào rồi đuôi ngân vang dịu dần, thay vì tiếng sin phẳng khô.
// File mp3 chỉ là đường lui khi trình duyệt không có AudioContext.
//
// Chính sách autoplay: mọi trình duyệt chặn phát tiếng trước khi user chạm vào
// trang. Vì vậy AudioContext chỉ được dựng/đánh thức trong lần click/keydown
// ĐẦU TIÊN (unlockAudio) — trước mốc đó playDoubleDing im lặng thoát, KHÔNG
// ném lỗi, KHÔNG log cảnh báo (tránh spam console).
// ============================================================================
(() => {
    'use strict';

    // Khóa localStorage giữ lựa chọn Bật/Tắt chuông của lễ tân (mặc định: BẬT).
    const STORAGE_KEY = 'scheduler_sound_enabled';

    // Đường lui khi không có Web Audio API. File là TÙY CHỌN — thiếu file thì
    // play() bị từ chối và ta nuốt gọn, chuông chỉ đơn giản không kêu.
    const FALLBACK_SRC = 'sounds/double-ding.mp3';

    // 2 nốt của tiếng "double ding": tần số (Hz), mốc bắt đầu và độ dài ngân (giây).
    // Nốt 2 vào sớm (80ms) và ngân dài hơn -> hai đuôi vang phủ nhau thành hợp âm.
    const NOTES = [
        { freq: 880, at: 0.00, dur: 0.25 },   // La chuẩn
        { freq: 1320, at: 0.08, dur: 0.35 }   // Mi — quãng 5 phía trên
    ];
    const PEAK_GAIN = 0.15;   // biên độ đỉnh — đủ nghe, không chói tai ở quầy

    // Tỉ lệ họa âm phi-điều-hòa (tubular bell) + độ to/độ dài tương đối của nó.
    const OVERTONE_RATIO = 2.76;
    const OVERTONE_GAIN_RATIO = 0.35;
    const OVERTONE_DUR_RATIO = 0.4;
    const ATTACK = 0.005;     // 5ms — gõ vào tức thì, vẫn không nghe tiếng "cụp"

    let ctx = null;            // AudioContext dùng chung (chỉ dựng sau user gesture)
    let unlocked = false;      // đã qua lần tương tác đầu tiên chưa
    let listening = false;     // đã gắn listener click/keydown chưa (chống gắn trùng)
    let fallbackAudio = null;  // <audio> lười khởi tạo cho nhánh đường lui

    // ---------------------------------------------------------------- trạng thái
    // Đọc/ghi lựa chọn chuông. Bọc try/catch vì localStorage có thể bị chặn
    // (chế độ riêng tư / cookie bị khóa) -> khi đó coi như BẬT và không lưu.
    function isEnabled() {
        try {
            return localStorage.getItem(STORAGE_KEY) !== 'false';
        } catch {
            return true;
        }
    }

    function setEnabled(on) {
        try {
            localStorage.setItem(STORAGE_KEY, on ? 'true' : 'false');
        } catch {
            /* không lưu được thì thôi — trạng thái vẫn đúng trong phiên hiện tại */
        }
        return !!on;
    }

    // ------------------------------------------------------------------ unlock
    // Gắn listener 1 LẦN cho click/keydown đầu tiên trên trang: đó là "user
    // gesture" hợp lệ để dựng + resume AudioContext. Gọi lặp lại vô hại
    // (idempotent) — SchedulerPage gọi ở lần render đầu của mỗi circuit.
    function unlockAudio() {
        if (listening || unlocked) return;
        listening = true;

        const onFirstGesture = () => {
            document.removeEventListener('click', onFirstGesture, true);
            document.removeEventListener('keydown', onFirstGesture, true);
            listening = false;
            ensureContext();
        };

        // capture:true để bắt được cả khi handler khác gọi stopPropagation().
        document.addEventListener('click', onFirstGesture, true);
        document.addEventListener('keydown', onFirstGesture, true);
    }

    // Dựng AudioContext (nếu chưa) và đánh thức nếu đang bị treo (suspended).
    // Trả về true khi context sẵn sàng phát.
    function ensureContext() {
        const AudioCtor = window.AudioContext || window.webkitAudioContext;
        if (!AudioCtor) return false;

        try {
            if (!ctx) ctx = new AudioCtor();
            if (ctx.state === 'suspended') {
                // resume() trả Promise — nuốt lỗi để không đẻ unhandled rejection
                // khi trình duyệt vẫn còn chặn (chưa có gesture thật).
                ctx.resume().catch(() => { });
            }
            unlocked = ctx.state === 'running';
            return unlocked;
        } catch {
            return false;
        }
    }

    // -------------------------------------------------------------------- phát
    // 1 thành phần sin + phong bì gain: attack cực nhanh (ATTACK) rồi tắt dần
    // theo hàm mũ suốt `dur` — hàm mũ mới cho ra đuôi ngân vang tự nhiên (chứ
    // không phải tiếng bị cắt cụt), và tránh luôn tiếng "cụp" đầu/cuối nốt.
    function playPartial(startAt, freq, dur, peak) {
        const osc = ctx.createOscillator();
        const gain = ctx.createGain();

        osc.type = 'sine';
        osc.frequency.setValueAtTime(freq, startAt);

        // exponentialRamp không nhận giá trị 0 -> dùng 0.0001 làm "gần như câm".
        gain.gain.setValueAtTime(0.0001, startAt);
        gain.gain.exponentialRampToValueAtTime(peak, startAt + ATTACK);
        gain.gain.exponentialRampToValueAtTime(0.0001, startAt + dur);

        osc.connect(gain);
        gain.connect(ctx.destination);

        osc.start(startAt);
        osc.stop(startAt + dur + 0.02);
    }

    // 1 nốt chuông = sóng gốc ngân dài + họa âm 2.76x nhỏ hơn/tắt sớm hơn.
    // Họa âm chỉ sống ở 40% đầu nốt: tai nghe ra cú "nẩy" loảng xoảng kim loại
    // lúc gõ, sau đó chỉ còn sóng gốc ngân dịu xuống.
    function playRingingNote(startAt, freq, dur) {
        playPartial(startAt, freq, dur, PEAK_GAIN);
        playPartial(
            startAt,
            freq * OVERTONE_RATIO,
            dur * OVERTONE_DUR_RATIO,
            PEAK_GAIN * OVERTONE_GAIN_RATIO);
    }

    // Đường lui: phát file mp3 tĩnh. Dùng khi trình duyệt không có Web Audio API.
    function playFallbackFile() {
        try {
            if (!fallbackAudio) {
                fallbackAudio = new Audio(FALLBACK_SRC);
                fallbackAudio.preload = 'auto';
            }
            fallbackAudio.currentTime = 0;
            // Thiếu file (404) hoặc bị chặn autoplay -> Promise reject, nuốt gọn.
            fallbackAudio.play()?.catch(() => { });
        } catch {
            /* im lặng: chuông chỉ là tín hiệu phụ, không được làm gãy luồng UI */
        }
    }

    // Điểm vào chính — SchedulerPage gọi qua JSInterop mỗi khi có tín hiệu từ
    // máy khác. TUYỆT ĐỐI không ném lỗi ra ngoài (JSInterop lỗi sẽ dội ngược
    // vào luồng xử lý SignalR của Blazor).
    function playDoubleDing() {
        try {
            if (!isEnabled()) return;

            if (!(window.AudioContext || window.webkitAudioContext)) {
                playFallbackFile();
                return;
            }

            // Chưa có gesture nào -> context còn 'suspended': bỏ qua lượt này
            // trong im lặng thay vì log cảnh báo mỗi lần Hub đẩy tín hiệu.
            if (!ensureContext() || !ctx || ctx.state !== 'running') return;

            const t0 = ctx.currentTime + 0.01;   // đệm 10ms cho lịch phát khỏi trễ nhịp
            for (const n of NOTES) playRingingNote(t0 + n.at, n.freq, n.dur);
        } catch {
            /* nuốt mọi lỗi audio — không bao giờ làm nghẽn luồng SignalR */
        }
    }

    // ------------------------------------------------------------------ export
    window.schedulerAudio = {
        unlock: unlockAudio,
        play: playDoubleDing,
        isEnabled,
        setEnabled
    };

    // Alias phẳng cho JSInterop gọn phía Blazor.
    window.playDoubleDing = playDoubleDing;
})();
