// Each feature in features/ is switched by the boolean key of the same name;
// its options are keys with that name as prefix.
import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';

import {LayoutOsd} from './features/layoutOsd.js';
import {RemoteAltFix} from './features/remoteAltFix.js';

const FEATURES = {
    'layout-osd': LayoutOsd,
    'remote-alt-fix': RemoteAltFix,
};

export default class GrigorovTweaks extends Extension {
    enable() {
        this._settings = this.getSettings();
        this._active = new Map();
        for (const key of Object.keys(FEATURES)) {
            this._settings.connectObject(`changed::${key}`, () => this._sync(key), this);
            this._sync(key);
        }
    }

    disable() {
        this._settings.disconnectObject(this);
        for (const key of [...this._active.keys()])
            this._stop(key);
        this._settings = null;
        this._active = null;
    }

    _sync(key) {
        const wanted = this._settings.get_boolean(key);
        if (wanted && !this._active.has(key)) {
            const feature = new FEATURES[key](this._settings);
            feature.enable();
            this._active.set(key, feature);
            console.log(`[grigorov-gnome-tweaks] ${key}: on`);
        } else if (!wanted && this._active.has(key)) {
            this._stop(key);
        }
    }

    _stop(key) {
        this._active.get(key).disable();
        this._active.delete(key);
        console.log(`[grigorov-gnome-tweaks] ${key}: off`);
    }
}
