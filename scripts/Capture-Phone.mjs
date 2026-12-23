/**
 * Photographs the phone app for the README: `node scripts/Capture-Phone.mjs`.
 * Three screens into docs/screenshots/, from invented settings, each dark
 * (plain name) and light (`-light`).
 *
 * It only ever talks to an EMULATOR. Seeding a state overwrites the app's
 * settings, token and device id included, so a real phone on USB is ignored
 * rather than offered. When no emulator is running it boots one headless and
 * read-only, which leaves the AVD exactly as it was, and stops it at the end.
 *
 * Needs the Android SDK, an AVD (PHONE_SHOTS_AVD, else the first one) and a
 * debug build of the app, which `run-as` requires; and ffmpeg for the WebP.
 */
import { execFileSync, spawn } from 'node:child_process';
import { createECDH } from 'node:crypto';
import { existsSync } from 'node:fs';
import { join, resolve } from 'node:path';

const PACKAGE = 'com.naimul.datausage';
const ROOT = resolve(import.meta.dirname, '..');
const OUT = join(ROOT, 'docs', 'screenshots');
const APK = join(ROOT, 'android', 'app', 'build', 'outputs', 'apk', 'debug', 'app-debug.apk');
const EXE = process.platform === 'win32' ? '.exe' : '';
const SDK = process.env.ANDROID_HOME ?? process.env.ANDROID_SDK_ROOT
    ?? join(process.env.LOCALAPPDATA ?? '', 'Android', 'Sdk');
const ADB = join(SDK, 'platform-tools', `adb${EXE}`);
const EMULATOR = join(SDK, 'emulator', `emulator${EXE}`);

/**
 * An adb server and an emulator port of the script's own. A server already
 * running may belong to another account, whose key the emulator refuses
 * ("unauthorized"), and restarting it could cut off someone else's phone. The
 * port is above the range a default server scans, so it never claims this one.
 */
const ENV = { ...process.env, ANDROID_ADB_SERVER_PORT: '5038' };
const EMULATOR_PORT = 5600;

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const MINUTE = 60_000;
const HOUR = 60 * MINUTE;

function emulators() {
    return execFileSync(ADB, ['devices'], { encoding: 'utf8', env: ENV }).split('\n')
        .map((l) => l.trim().split(/\s+/)).filter(([id, state]) => id?.startsWith('emulator-') && state === 'device')
        .map(([id]) => id);
}

let serial = '';
const adb = (...args) => execFileSync(ADB, ['-s', serial, ...args], { encoding: 'utf8', maxBuffer: 1 << 26, env: ENV });
const sh = (command) => adb('shell', command);
/** For a command whose failure is fine: a setting this Android version lacks. */
const trySh = (command) => { try {
    return sh(command);
}
catch {
    return '';
} };

/** Stops the emulator this script started. Its window-less engine is a child process that outlives a plain kill on Windows. */
function stop(child) {
    try {
        adb('emu', 'kill');
        return;
    }
    catch { /* never became reachable */ }
    if (process.platform === 'win32') {
        try {
            execFileSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { stdio: 'ignore' });
        }
        catch { /* already gone */ }
    }
    else
        child.kill();
}

async function boot() {
    const running = emulators();
    if (running.length) {
        serial = running[0];
        return null;
    }
    const avds = execFileSync(EMULATOR, ['-list-avds'], { encoding: 'utf8' }).split('\n').map((l) => l.trim()).filter((l) => /^[\w.-]+$/.test(l));
    const avd = process.env.PHONE_SHOTS_AVD ?? avds[0];
    if (!avd)
        throw new Error('No emulator is running and no AVD exists. Create one in Android Studio.');
    console.log(`booting ${avd}, headless and read-only`);
    const child = spawn(EMULATOR, ['-avd', avd, '-no-window', '-no-audio', '-no-boot-anim', '-no-snapshot', '-read-only', '-port', String(EMULATOR_PORT)], { stdio: 'ignore', env: ENV });
    const until = Date.now() + 4 * MINUTE;
    while (Date.now() < until) {
        if (child.exitCode !== null)
            throw new Error(`The emulator exited with ${child.exitCode}.`);
        const up = emulators();
        if (up.length) {
            serial = up[0];
            if (trySh('getprop sys.boot_completed').trim() === '1') {
                await sleep(5000);
                return child;
            }
        }
        await sleep(2000);
    }
    stop(child);
    throw new Error('The emulator did not finish booting in four minutes.');
}

/** The app's settings file, as SharedPreferences writes it. */
function seed(values) {
    const xml = `<?xml version='1.0' encoding='utf-8' standalone='yes' ?>\n<map>\n${Object.entries(values).map(([k, v]) => {
        if (typeof v === 'boolean')
            return `<boolean name="${k}" value="${v}" />`;
        if (typeof v === 'string')
            return `<string name="${k}">${v}</string>`;
        return k === 'sync_hours' ? `<int name="${k}" value="${v}" />` : `<long name="${k}" value="${v}" />`;
    }).join('\n')}\n</map>\n`;
    sh(`am force-stop ${PACKAGE}`);
    execFileSync(ADB, ['-s', serial, 'shell', `run-as ${PACKAGE} sh -c 'mkdir -p shared_prefs && cat > shared_prefs/data-usage.xml'`], { input: xml, env: ENV });
}

/** Centre of the first element showing this text, or null. */
function find(text) {
    sh('uiautomator dump /sdcard/ui.xml');
    const xml = sh('cat /sdcard/ui.xml');
    const at = xml.match(new RegExp(`text="${text}"[^>]*bounds="\\[(\\d+),(\\d+)\\]\\[(\\d+),(\\d+)\\]"`));
    return at ? [(Number(at[1]) + Number(at[3])) / 2, (Number(at[2]) + Number(at[4])) / 2] : null;
}

async function open() {
    sh(`am start -W -n ${PACKAGE}/.MainActivity`);
    await sleep(1500);
}

async function scrollToEnd() {
    for (let i = 0; i < 3; i++)
        sh('input swipe 540 1800 540 500 200');
    await sleep(1200);
}

async function shoot(name) {
    const png = execFileSync(ADB, ['-s', serial, 'exec-out', 'screencap', '-p'], { maxBuffer: 1 << 26, env: ENV });
    execFileSync('ffmpeg', ['-v', 'error', '-y', '-i', '-', '-c:v', 'libwebp', '-quality', '92', join(OUT, `${name}.webp`)], { input: png });
    console.log(`${name}.webp`);
}

/** A public key nobody holds the private half of worth protecting: scalar 7. */
function demoKey() {
    const ecdh = createECDH('prime256v1');
    ecdh.setPrivateKey(Buffer.from('07'.padStart(64, '0'), 'hex'));
    const spki = Buffer.from('3059301306072a8648ce3d020106082a8648ce3d030107034200', 'hex');
    return Buffer.concat([spki, ecdh.getPublicKey()]).toString('base64');
}

async function main() {
    if (!existsSync(APK))
        throw new Error(`No debug build at ${APK}. Build it first: cd android && .\\gradlew.bat assembleDebug`);
    const started = await boot();
    try {
        adb('install', '-r', '-t', APK);
        sh(`pm clear ${PACKAGE}`);
        trySh(`pm grant ${PACKAGE} android.permission.POST_NOTIFICATIONS`);
        // No network: a booked sync would run at once, fail against an address
        // that does not exist, and put its error on the status card.
        trySh('svc wifi disable');
        trySh('svc data disable');
        // The status bar's own demo mode: a full battery and no stray icons.
        sh('settings put global sysui_demo_allowed 1');
        const bar = (args) => trySh(`am broadcast -a com.android.systemui.demo -e command ${args}`);
        bar('enter');
        bar('clock -e hhmm 0930');
        bar('battery -e level 100 -e plugged false');
        bar('network -e wifi show -e level 4 -e fully true');
        bar('network -e mobile hide');
        bar('notifications -e visible false');

        for (const light of [false, true]) {
            const suffix = light ? '-light' : '';
            // First launch: what is missing, and the button that fixes it.
            sh(`appops set ${PACKAGE} GET_USAGE_STATS ignore`);
            seed({ device_id: 'de300000-0000-4000-8000-000000000001', light_theme: light });
            await open();
            await shoot(`android-reporter-setup${suffix}`);

            // Working, through the inbox set up from the PC.
            sh(`appops set ${PACKAGE} GET_USAGE_STATS allow`);
            const now = Date.now();
            const working = {
                device_id: 'de300000-0000-4000-8000-000000000001',
                server_url: 'http://192.168.1.20:7843',
                token: 'demo-token-not-a-real-one',
                light_theme: light,
                sync_hours: 6,
                synced_through: Math.floor(now / (2 * HOUR)) * 2 * HOUR,
                last_result: 'OK',
                last_result_at: now - 12 * MINUTE,
                last_success_at: now - 12 * MINUTE,
                inbox_url: 'https://example.supabase.co/functions/v1/inbox',
                inbox_key: demoKey(),
            };
            seed(working);
            await open();
            // Pressing the chosen interval books the job, which the status card reports.
            await scrollToEnd();
            const chip = find('6h');
            if (!chip)
                throw new Error('The 6h interval button is not on screen.');
            sh(`input tap ${chip[0]} ${chip[1]}`);
            await sleep(500);
            for (let i = 0; i < 3; i++)
                sh('input swipe 540 700 540 2000 200');
            await sleep(1200);
            await shoot(`android-reporter-status${suffix}`);

            // The same screen, scrolled to what sits below the fold.
            seed(working);
            await open();
            await scrollToEnd();
            await shoot(`android-reporter-inbox${suffix}`);
        }
    }
    finally {
        if (started) {
            stop(started);
        }
        else {
            trySh('am broadcast -a com.android.systemui.demo -e command exit');
            trySh('svc wifi enable');
            trySh('svc data enable');
        }
        try {
            execFileSync(ADB, ['kill-server'], { env: ENV });
        }
        catch { /* already gone */ }
    }
}

main().catch((e) => {
    console.error(e instanceof Error ? e.message : e);
    process.exitCode = 1;
});
