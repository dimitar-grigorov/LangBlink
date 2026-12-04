import Clutter from 'gi://Clutter';
import {getInputSourceManager} from 'resource:///org/gnome/shell/ui/status/keyboard.js';

export class RemoteAltFix {
    constructor(settings) {
        this._settings = settings;
    }

    enable() {
        const seat = Clutter.get_default_backend().get_default_seat();
        this._keyboard = seat.create_virtual_device(Clutter.InputDeviceType.KEYBOARD_DEVICE);
        getInputSourceManager().connectObject('current-source-changed',
            () => this._onSourceChanged(), this);
    }

    disable() {
        getInputSourceManager().disconnectObject(this);
        this._keyboard = null;
    }

    // GNOME eats the Shift of Alt+Shift, so the remote side sees a lone Alt and opens the app
    // menu. A Ctrl tap while Alt is held makes it Alt+Ctrl, which Windows ignores.
    _onSourceChanged() {
        const wmClass = global.display.focus_window?.get_wm_class();
        const [, , mods] = global.get_pointer();
        const altHeld = (mods & Clutter.ModifierType.MOD1_MASK) !== 0;
        if (!altHeld || !this._settings.get_strv('remote-alt-fix-apps').includes(wmClass))
            return;

        const time = Clutter.get_current_event_time() * 1000;  // ms → µs
        this._keyboard.notify_keyval(time, Clutter.KEY_Control_L, Clutter.KeyState.PRESSED);
        this._keyboard.notify_keyval(time + 1, Clutter.KEY_Control_L, Clutter.KeyState.RELEASED);
        console.log(`[grigorov-gnome-tweaks] remote-alt-fix: Ctrl tapped in ${wmClass}`);
    }
}
