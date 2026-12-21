// Reports whether Shift is held, so the range sliders can snap to segment edges while dragging.
// The slider handles dragging in its own script and never sees modifier keys, so this tracks them separately.
export function trackShift(dotNet) {
    let held = false;

    const set = value => {
        if (value === held) return;
        held = value;
        dotNet.invokeMethodAsync("SetShiftHeld", value).catch(() => { });
    };

    const onKey = event => { if (event.key === "Shift") set(event.type === "keydown"); };
    // Pointer events also carry the modifier state, which covers Shift pressed while another window had focus.
    const onPointer = event => set(event.shiftKey);
    const onBlur = () => set(false);

    window.addEventListener("keydown", onKey);
    window.addEventListener("keyup", onKey);
    window.addEventListener("pointerdown", onPointer, true);
    window.addEventListener("pointermove", onPointer, true);
    window.addEventListener("blur", onBlur);

    return {
        dispose: () => {
            window.removeEventListener("keydown", onKey);
            window.removeEventListener("keyup", onKey);
            window.removeEventListener("pointerdown", onPointer, true);
            window.removeEventListener("pointermove", onPointer, true);
            window.removeEventListener("blur", onBlur);
        }
    };
}
