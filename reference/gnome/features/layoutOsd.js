import Clutter from 'gi://Clutter';
import GLib from 'gi://GLib';
import Pango from 'gi://Pango';
import St from 'gi://St';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';
import {getInputSourceManager} from 'resource:///org/gnome/shell/ui/status/keyboard.js';

const FLAGS = {us: '🇺🇸', gb: '🇬🇧', bg: '🇧🇬', de: '🇩🇪', ru: '🇷🇺'};
const EMOJI_FONT = ' font_family="Noto Color Emoji" weight="normal"';
const FADE_MS = 150;

export class LayoutOsd {
    constructor(settings) {
        this._settings = settings;
    }

    enable() {
        // Not reactive and not tracked as chrome: no focus, clicks go to the window below.
        this._label = new St.Label({reactive: false, visible: false});
        this._label.clutter_text.ellipsize = Pango.EllipsizeMode.NONE;
        Main.uiGroup.add_child(this._label);

        getInputSourceManager().connectObject('current-source-changed', () => this._show(), this);
        // Changing an option in the prefs window shows a live preview.
        this._settings.connectObject('changed', (_settings, key) => {
            if (key.startsWith('layout-osd-'))
                this._show();
        }, this);
    }

    disable() {
        getInputSourceManager().disconnectObject(this);
        this._settings.disconnectObject(this);
        this._clearTimeout();
        this._label.destroy();
        this._label = null;
    }

    // One label with two sized spans, so the background fits both.
    _markup(source) {
        const s = this._settings;
        const span = (sizeKey, text, attrs = '') =>
            `<span size="${s.get_int(sizeKey) * 1024}"${attrs}>${text}</span>`;
        const parts = [];

        // For bold text Pango picks DejaVu, which draws flags as boxed letters.
        const flag = FLAGS[source.xkbId?.split('+')[0]];
        if (flag && s.get_boolean('layout-osd-show-flag'))
            parts.push(span('layout-osd-flag-size', flag, EMOJI_FONT));
        if (s.get_boolean('layout-osd-show-text'))
            parts.push(span('layout-osd-text-size',
                GLib.markup_escape_text(source.shortName.toUpperCase(), -1)));

        return parts.join(' ');
    }

    _show() {
        const source = getInputSourceManager().currentSource;
        const monitor = Main.layoutManager.currentMonitor;
        const markup = source ? this._markup(source) : '';
        if (!markup || !monitor)
            return;

        const s = this._settings;
        const label = this._label;
        label.clutter_text.set_markup(markup);
        label.style = 'font-weight: bold; color: white; padding: 6px 14px; border-radius: 14px; ' +
            `background-color: rgba(30, 30, 30, ${s.get_int('layout-osd-opacity') / 100}); ` +
            `border: ${s.get_int('layout-osd-border-width')}px solid rgba(255, 255, 255, 0.4);`;
        // Measure with the new style applied, not the previous one.
        label.ensure_style();

        const [, width] = label.get_preferred_width(-1);
        const [, height] = label.get_preferred_height(-1);
        label.set_position(
            Math.round(monitor.x + (monitor.width - width) / 2),
            Math.round(monitor.y + monitor.height * s.get_int('layout-osd-position') / 100 -
                height / 2));
        Main.uiGroup.set_child_above_sibling(label, null);

        this._clearTimeout();
        label.remove_all_transitions();
        label.opacity = 255;
        label.show();

        // A timer, not an ease() delay: GNOME disables animations in remote sessions.
        const duration = s.get_int('layout-osd-duration');
        this._timeoutId = GLib.timeout_add(GLib.PRIORITY_DEFAULT, duration, () => {
            this._timeoutId = 0;
            label.ease({
                opacity: 0,
                duration: FADE_MS,
                mode: Clutter.AnimationMode.EASE_OUT_QUAD,
                onComplete: () => label.hide(),
            });
            return GLib.SOURCE_REMOVE;
        });
    }

    _clearTimeout() {
        if (this._timeoutId) {
            GLib.source_remove(this._timeoutId);
            this._timeoutId = 0;
        }
    }
}
