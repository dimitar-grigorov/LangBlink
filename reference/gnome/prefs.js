import Adw from 'gi://Adw';
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import Gtk from 'gi://Gtk';
import {ExtensionPreferences} from 'resource:///org/gnome/Shell/Extensions/js/extensions/prefs.js';

export default class GrigorovTweaksPrefs extends ExtensionPreferences {
    fillPreferencesWindow(window) {
        const settings = this.getSettings();
        const page = new Adw.PreferencesPage();
        window.add(page);

        // The prefs service outlives the window: drop manual handlers on close.
        const handlers = [];
        const onChange = (keys, callback) => {
            for (const key of keys)
                handlers.push(settings.connect(`changed::${key}`, callback));
            callback();
        };
        window.connect('close-request', () => handlers.forEach(id => settings.disconnect(id)));

        const group = (title = '', description = '') => {
            const g = new Adw.PreferencesGroup({title, description});
            page.add(g);
            return g;
        };
        const switchRow = (key, title) => {
            const row = new Adw.SwitchRow({title});
            settings.bind(key, row, 'active', Gio.SettingsBindFlags.DEFAULT);
            return row;
        };
        const spinRow = (key, title, min, max, step) => {
            const row = Adw.SpinRow.new_with_range(min, max, step);
            row.title = title;
            settings.bind(key, row, 'value', Gio.SettingsBindFlags.DEFAULT);
            return row;
        };
        const activeWhen = (key, widget) =>
            settings.bind(key, widget, 'sensitive', Gio.SettingsBindFlags.GET);

        // Layout OSD
        const osd = group('Layout OSD',
            'A bubble with the keyboard layout on every switch, also over password dialogs. ' +
            'It never takes focus.');

        const enabled = switchRow('layout-osd', 'Enabled');
        const keyboardSettings = new Gtk.Button({
            icon_name: 'emblem-system-symbolic',
            tooltip_text: 'Keyboard layouts (GNOME Settings)',
            valign: Gtk.Align.CENTER,
            css_classes: ['flat'],
        });
        keyboardSettings.connect('clicked',
            () => GLib.spawn_command_line_async('gnome-control-center keyboard'));
        enabled.add_suffix(keyboardSettings);
        osd.add(enabled);

        const shown = [['layout-osd-show-flag', 'Show flag'], ['layout-osd-show-text', 'Show text']];
        for (const [key, title] of shown) {
            const row = switchRow(key, title);
            activeWhen('layout-osd', row);
            osd.add(row);
        }

        const warning = new Adw.ActionRow({
            title: 'Nothing will be shown — turn on the flag or the text',
        });
        warning.add_prefix(new Gtk.Image({icon_name: 'dialog-warning-symbolic'}));
        warning.add_css_class('warning');
        osd.add(warning);
        onChange(['layout-osd-show-flag', 'layout-osd-show-text'], () => {
            warning.visible = !settings.get_boolean('layout-osd-show-flag') &&
                !settings.get_boolean('layout-osd-show-text');
        });

        const look = group('Appearance');
        activeWhen('layout-osd', look);
        const flagSize = spinRow('layout-osd-flag-size', 'Flag size (pt)', 8, 48, 1);
        const textSize = spinRow('layout-osd-text-size', 'Text size (pt)', 8, 48, 1);
        activeWhen('layout-osd-show-flag', flagSize);
        activeWhen('layout-osd-show-text', textSize);
        for (const row of [
            flagSize,
            textSize,
            spinRow('layout-osd-duration', 'Duration (ms)', 200, 5000, 100),
            spinRow('layout-osd-position', 'Vertical position (% of height)', 0, 100, 5),
            spinRow('layout-osd-opacity', 'Background opacity (%)', 0, 100, 5),
            spinRow('layout-osd-border-width', 'Border (px)', 0, 4, 1),
        ])
            look.add(row);

        // Remote Alt fix
        const remote = group('Remote Alt fix',
            "Alt+Shift in a remote desktop window doesn't open the remote app's menu.");
        remote.add(switchRow('remote-alt-fix', 'Enabled'));

        // A string list has no widget binding: edit it as comma-separated text.
        const apps = new Adw.EntryRow({
            title: 'Apps (WM class, comma-separated)',
            show_apply_button: true,
        });
        apps.connect('apply', () => settings.set_strv('remote-alt-fix-apps',
            apps.text.split(',').map(app => app.trim()).filter(Boolean)));
        onChange(['remote-alt-fix-apps'], () => {
            apps.text = settings.get_strv('remote-alt-fix-apps').join(', ');
        });
        activeWhen('remote-alt-fix', apps);
        remote.add(apps);

        // Reset
        const reset = new Adw.ButtonRow({title: 'Reset all to defaults'});
        reset.add_css_class('destructive-action');
        reset.connect('activated', () => {
            for (const key of settings.settings_schema.list_keys())
                settings.reset(key);
        });
        group().add(reset);
    }
}
