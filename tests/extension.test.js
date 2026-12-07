'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
const { EventEmitter } = require('node:events');

const source = fs.readFileSync(path.join(__dirname, '..', 'src', 'extension.js'), 'utf8');

function loadExtension(options = {}) {
    const commands = new Map();
    const children = [];
    const errors = [];
    const executions = [];
    const directories = [];
    const state = { enabled: options.enabled ?? true, selection: undefined };
    let listener;
    const configuration = {
        get(key, fallback) {
            if (key === 'enabled') return state.enabled;
            if (key === 'logDirectory') return options.logDirectory ?? '';
            return fallback;
        },
        async update(key, value) {
            state[key] = value;
            listener?.({ affectsConfiguration: name => name === 'closeToTaskbar.enabled' });
        }
    };
    const vscode = {
        env: { appRoot: 'C:\\VSCode\\resources\\app' },
        l10n: { t: message => message },
        ConfigurationTarget: { Global: 1 },
        workspace: {
            getConfiguration: () => configuration,
            onDidChangeConfiguration(callback) {
                listener = callback;
                return { dispose() {} };
            }
        },
        commands: {
            registerCommand(name, callback) {
                commands.set(name, callback);
                return { dispose() {} };
            },
            async executeCommand(name) { executions.push(name); }
        },
        window: {
            createOutputChannel() { return { appendLine() {}, dispose() {} }; },
            showErrorMessage(message) { errors.push(message); },
            async showWarningMessage() { return state.selection; }
        }
    };
    const mockFs = {
        existsSync: () => true,
        mkdirSync(directory) { directories.push(directory); }
    };
    const childProcess = {
        spawn(executable, args, settings) {
            const child = new EventEmitter();
            child.unref = () => {};
            children.push({ executable, args, settings });
            queueMicrotask(() => {
                if (options.spawnError) {
                    child.emit('error', new Error('component unavailable'));
                    return;
                }
                child.emit('spawn');
                if (args.includes('--stop') || args.includes('--release')) child.emit('exit', 0);
            });
            return child;
        }
    };
    const module = { exports: {} };
    vm.runInNewContext(source, {
        module,
        process: { platform: options.platform ?? 'win32', execPath: 'C:\\VSCode\\Code.exe', pid: 123 },
        require(name) {
            return { vscode, path: path.win32, fs: mockFs, child_process: childProcess }[name];
        }
    });
    const context = {
        extensionPath: 'C:\\extensions\\keep-vscode',
        globalStorageUri: { fsPath: 'C:\\storage\\keep-vscode' },
        subscriptions: []
    };
    module.exports.activate(context);
    return { extension: module.exports, commands, children, errors, executions, directories, state };
}

test('uses host extension storage and launches a hidden component', async () => {
    const instance = loadExtension();
    await Promise.resolve();
    assert.deepEqual(instance.directories, ['C:\\storage\\keep-vscode']);
    assert.equal(instance.children.length, 1);
    assert.equal(instance.children[0].settings.windowsHide, true);
    assert.ok(instance.children[0].args.includes('C:\\storage\\keep-vscode\\native.log'));
});

test('custom log location is used without a developer-specific path', () => {
    const instance = loadExtension({ logDirectory: 'D:\\project\\runtime' });
    assert.deepEqual(instance.directories, ['D:\\project\\runtime']);
    assert.ok(instance.children[0].args.includes('D:\\project\\runtime\\native.log'));
});

test('already-enabled command can restart a missing component', async () => {
    const instance = loadExtension();
    await instance.commands.get('closeToTaskbar.enable')();
    assert.equal(instance.children.length, 2);
    assert.equal(instance.children[1].args.includes('--stop'), false);
});

test('disabled configuration skips startup and can be enabled', async () => {
    const instance = loadExtension({ enabled: false });
    assert.equal(instance.children.length, 0);
    await instance.commands.get('closeToTaskbar.enable')();
    assert.equal(instance.children.length, 1);
    assert.equal(instance.state.enabled, true);
});

test('disable command stops the shared component', async () => {
    const instance = loadExtension();
    await instance.commands.get('closeToTaskbar.disable')();
    assert.ok(instance.children.at(-1).args.includes('--stop'));
});

test('cancel keeps the editor open and confirmed quit uses the VS Code command', async () => {
    const instance = loadExtension();
    await instance.commands.get('closeToTaskbar.exit')();
    assert.deepEqual(instance.executions, []);
    instance.state.selection = 'Quit';
    await instance.commands.get('closeToTaskbar.exit')();
    assert.deepEqual(instance.executions, ['workbench.action.quit']);
});

test('deactivation waits for the owner-release process', async () => {
    const instance = loadExtension();
    await instance.extension.deactivate();
    assert.ok(instance.children.at(-1).args.includes('--release'));
});

test('component startup failure is reported', async () => {
    const instance = loadExtension({ spawnError: true });
    await Promise.resolve();
    assert.equal(instance.errors.length, 1);
});

test('non-Windows activation does not start the native component', () => {
    const instance = loadExtension({ platform: 'linux' });
    assert.equal(instance.children.length, 0);
    assert.equal(instance.commands.size, 0);
});
