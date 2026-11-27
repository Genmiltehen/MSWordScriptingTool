import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import {
    LanguageClient,
    LanguageClientOptions,
    ServerOptions
} from 'vscode-languageclient/node';

let client: LanguageClient | undefined;

export async function activate(context: vscode.ExtensionContext): Promise<void> {
    const settings = vscode.workspace.getConfiguration('docsrc.languageServer');
    const dotnetPath = settings.get<string>('dotnetPath') || 'dotnet';
    const serverPath = resolveServerPath(settings.get<string>('path'), context);

    if (!serverPath || !fs.existsSync(serverPath)) {
        void vscode.window.showErrorMessage(
            'Сервер docsrc не найден. Соберите Md2Docx.Lsp или задайте docsrc.languageServer.path.'
        );
        return;
    }

    const env = { ...process.env };
    if (settings.get<boolean>('enableLogging')) {
        env.MD2DOCX_LSP_LOG = '1';
    }

    const serverOptions: ServerOptions = {
        command: dotnetPath,
        args: [serverPath, '--stdio'],
        options: { env }
    };

    const configAssembly = resolveOptionalPath(settings.get<string>('configAssembly'), context);
    const clientOptions: LanguageClientOptions = {
        documentSelector: [
            { scheme: 'file', language: 'docsrc' },
            { scheme: 'untitled', language: 'docsrc' }
        ],
        diagnosticCollectionName: 'docsrc',
        outputChannelName: 'docsrc Language Server',
        synchronize: {
            fileEvents: vscode.workspace.createFileSystemWatcher('**/*.docsrc')
        },
        initializationOptions: configAssembly ? { configAssembly } : undefined
    };

    client = new LanguageClient(
        'docsrc',
        'docsrc Language Server',
        serverOptions,
        clientOptions
    );
    context.subscriptions.push(client);
    await client.start();
}

export async function deactivate(): Promise<void> {
    if (client) {
        await client.stop();
        client = undefined;
    }
}

function resolveServerPath(configured: string | undefined, context: vscode.ExtensionContext): string | undefined {
    const explicit = resolveOptionalPath(configured, context);
    if (explicit) {
        return explicit;
    }

    const packaged = context.asAbsolutePath(path.join('server', 'Md2Docx.Lsp.dll'));
    if (fs.existsSync(packaged)) {
        return packaged;
    }

    // Режим разработки: сервер собирается изsolution в ../src/Md2Docx.Lsp.
    return context.asAbsolutePath(
        path.join('..', 'src', 'Md2Docx.Lsp', 'bin', 'Debug', 'net10.0', 'Md2Docx.Lsp.dll')
    );
}

function resolveOptionalPath(value: string | undefined, context: vscode.ExtensionContext): string | undefined {
    if (!value || value.trim().length === 0) {
        return undefined;
    }

    let resolved = value.trim();
    const workspaceFolder = vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
    resolved = resolved.replace('${workspaceFolder}', workspaceFolder ?? '');
    resolved = resolved.replace(/^~([\\/])/, (_, separator: string) =>
        (process.env.USERPROFILE ?? process.env.HOME ?? '') + separator
    );

    return path.isAbsolute(resolved) ? resolved : context.asAbsolutePath(resolved);
}
