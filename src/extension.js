'use strict';

const vscode = require('vscode');
const path = require('path');
const fs = require('fs');
const { spawn } = require('child_process');

let context;
let codeExecutable;
let logDirectory;
let output;
let disposed = false;

function findCodeExecutable() {
    if (path.basename(process.execPath).toLowerCase() === 'code.exe') {
        return process.execPath;
    }
    let folder = vscode.env.appRoot;
    for (let depth = 0; depth < 5; depth++) {
        const candidate = path.join(folder, 'Code.exe');
        if (fs.existsSync(candidate)) return candidate;
        folder = path.dirname(folder);
    }
    throw new Error('The current VS Code executable could not be located.');
}

function reportFailure(message) {
    output.appendLine(message);
    if (!disposed) {
        void vscode.window.showErrorMessage(vscode.l10n.t('Keep VS Code could not start its Windows component. See the Keep VS Code output channel.'));
    }
}

function runCompanion(extra = [], reportErrors = true) {
    const executable = path.join(context.extensionPath, 'native', 'bin', 'KeepVSCode.exe');
    return new Promise(resolve => {
        const child = spawn(executable, [
            '--code-path', codeExecutable,
            '--owner', String(process.pid),
            '--log', path.join(logDirectory, 'native.log'),
            ...extra
        ], { windowsHide: true, stdio: 'ignore' });
        child.once('error', error => {
            if (reportErrors) reportFailure(error.message);
            resolve(false);
        });
        child.once('spawn', () => {
            if (extra.length === 0) resolve(true);
        });
        child.once('exit', exitCode => {
            if (exitCode !== 0 && reportErrors) {
                reportFailure('Windows component exit code: ' + exitCode);
            }
            if (extra.length !== 0) resolve(exitCode === 0);
        });
        child.unref();
    });
}

function applyEnabledState() {
    const enabled = vscode.workspace.getConfiguration('closeToTaskbar').get('enabled', true);
    return runCompanion(enabled ? [] : ['--stop']);
}

async function setEnabled(enabled) {
    const configuration = vscode.workspace.getConfiguration('closeToTaskbar');
    if (configuration.get('enabled', true) === enabled) {
        return applyEnabledState();
    }
    await configuration.update('enabled', enabled, vscode.ConfigurationTarget.Global);
}

function activate(extensionContext) {
    if (process.platform !== 'win32') return;
    context = extensionContext;
    disposed = false;
    output = vscode.window.createOutputChannel('Keep VS Code');
    context.subscriptions.push(output);

    try {
        codeExecutable = findCodeExecutable();
        const customDirectory = vscode.workspace.getConfiguration('keepVSCode').get('logDirectory', '').trim();
        logDirectory = customDirectory || context.globalStorageUri.fsPath;
        fs.mkdirSync(logDirectory, { recursive: true });
    } catch (error) {
        reportFailure(error.message);
        return;
    }

    context.subscriptions.push(
        vscode.commands.registerCommand('closeToTaskbar.enable', () => setEnabled(true)),
        vscode.commands.registerCommand('closeToTaskbar.disable', () => setEnabled(false)),
        vscode.commands.registerCommand('closeToTaskbar.exit', async () => {
            const quitLabel = vscode.l10n.t('Quit');
            const choice = await vscode.window.showWarningMessage(
                vscode.l10n.t('Quit VS Code?'), { modal: true }, quitLabel
            );
            if (choice === quitLabel) {
                await vscode.commands.executeCommand('workbench.action.quit');
            }
        }),
        vscode.workspace.onDidChangeConfiguration(event => {
            if (event.affectsConfiguration('closeToTaskbar.enabled')) {
                void applyEnabledState();
            }
        })
    );

    if (vscode.workspace.getConfiguration('closeToTaskbar').get('enabled', true)) {
        void runCompanion();
    }
}

async function deactivate() {
    disposed = true;
    if (context && codeExecutable && logDirectory) {
        await runCompanion(['--release'], false);
    }
}

module.exports = { activate, deactivate };
