import glob
import json
import os
import re
import xml.etree.ElementTree as ET


def check_swift_delimiters(txt):
    i, n = 0, len(txt)
    stack = []
    errors = []
    mode = [('code', 0)]
    in_sl = False
    in_ml = 0

    while i < n:
        c = txt[i]
        nxt = txt[i:i + 2]
        nxt3 = txt[i:i + 3]
        cur_mode, depth = mode[-1]

        if in_sl:
            if c == '\n':
                in_sl = False
            i += 1
            continue
        if in_ml > 0:
            if nxt == '/*':
                in_ml += 1
                i += 2
                continue
            if nxt == '*/':
                in_ml -= 1
                i += 2
                continue
            i += 1
            continue

        if cur_mode == 'str':
            if nxt == '\\(':
                mode.append(('interp', 1))
                stack.append(('(', i))
                i += 2
                continue
            if c == '\\':
                i += 2
                continue
            if c == '"':
                mode.pop()
            i += 1
            continue

        if cur_mode == 'triple':
            if nxt == '\\(':
                mode.append(('interp', 1))
                stack.append(('(', i))
                i += 2
                continue
            if c == '\\':
                i += 2
                continue
            if nxt3 == '"""':
                mode.pop()
                i += 3
                continue
            i += 1
            continue

        if nxt == '//':
            in_sl = True
            i += 2
            continue
        if nxt == '/*':
            in_ml += 1
            i += 2
            continue
        if nxt3 == '"""':
            mode.append(('triple', 0))
            i += 3
            continue
        if c == '"':
            mode.append(('str', 0))
            i += 1
            continue
        if c in '{[(':
            stack.append((c, i))
            if cur_mode == 'interp' and c == '(':
                mode[-1] = ('interp', depth + 1)
        elif c in '}])':
            if not stack:
                errors.append(f'Unmatched {c} at offset {i}')
            else:
                top, _ = stack.pop()
                expected = '{[('['}])'.index(c)]
                if top != expected:
                    errors.append(f'Mismatched {top} vs {c} at offset {i}')
            if cur_mode == 'interp' and c == ')':
                if depth == 1:
                    mode.pop()
                else:
                    mode[-1] = ('interp', depth - 1)
        i += 1

    if stack:
        errors.append(f'Unclosed delimiters: {[x[0] for x in stack[:8]]}')
    if len(mode) != 1:
        errors.append(f'Unclosed string/interpolation mode: {mode}')
    return errors


def check_swift_dir(root, dir_rel, label, forbid_macos=False, forbid_uikit=False):
    search_root = os.path.join(root, dir_rel)
    swift_files = sorted(glob.glob(os.path.join(search_root, '**', '*.swift'), recursive=True))
    print(f'=== {label}: {len(swift_files)} Swift files ===')
    errors = []
    for f in swift_files:
        raw = open(f, 'rb').read()
        rel = os.path.relpath(f, root)
        if b'\r\n' in raw:
            errors.append(f'CRLF in {rel}')
        txt = raw.decode('utf-8')
        if re.search(r'#+"[^"]*?"#+', txt):
            errors.append(f'Swift raw string literal (#"..."#) forbidden: {rel}')
        if forbid_macos:
            for bad in ['import AppKit', 'NSImage', 'NSWindow', 'NSApplication', 'NSWorkspace', 'NSPasteboard', 'NSOpenPanel', 'NSColor']:
                if re.search(r'\b' + re.escape(bad) + r'\b', txt):
                    errors.append(f'macOS-only symbol {bad} in {rel}')
        if forbid_uikit:
            for bad in ['import UIKit', 'import AppKit']:
                if re.search(r'\b' + re.escape(bad) + r'\b', txt):
                    errors.append(f'Platform UI import {bad} forbidden in {rel}')
        for e in check_swift_delimiters(txt):
            errors.append(f'{rel}: {e}')
    return swift_files, errors


def check_cross_module_core(root):
    errors = []
    core_dir = os.path.join(root, 'apple-core', 'Sources', 'QuarkBoxCore')
    core_files = sorted(glob.glob(os.path.join(core_dir, '*.swift')))
    core_names = {os.path.basename(p) for p in core_files}
    core_symbols = set()

    for p in core_files:
        rel = os.path.relpath(p, root)
        txt = open(p, encoding='utf-8').read()
        for m in re.finditer(r'public\s+(?:final\s+)?(struct|class|enum|actor)\s+([A-Za-z0-9_]+)', txt):
            kind, tname = m.group(1), m.group(2)
            core_symbols.add(tname)
            if kind in ('struct', 'class', 'actor'):
                chunk = txt[m.end():m.end() + 2200]
                has_init = bool(re.search(r'public\s+(?:convenience\s+)?init\s*\(', chunk))
                has_singleton = bool(re.search(r'public\s+static\s+(?:let|var)\s+shared\b', chunk))
                if not has_init and not has_singleton:
                    errors.append(f'{rel}: public {kind} {tname} missing explicit public init')

    # Ensure duplicated Core files were removed from macos/ & ios/
    for folder in [os.path.join(root, 'macos', 'Sources', 'QuarkBox'), os.path.join(root, 'ios', 'Sources', 'Core')]:
        for dup in sorted(os.listdir(folder)):
            if dup in core_names:
                errors.append(f'Duplicate core file still exists: {os.path.relpath(os.path.join(folder, dup), root)}')

    # Ensure every macos/ios Swift file using QuarkBoxCore symbols imports QuarkBoxCore
    app_files = sorted(
        glob.glob(os.path.join(root, 'macos', 'Sources', 'QuarkBox', '*.swift'))
        + glob.glob(os.path.join(root, 'ios', 'Sources', '**', '*.swift'), recursive=True)
    )
    for p in app_files:
        rel = os.path.relpath(p, root)
        txt = open(p, encoding='utf-8').read()
        used = [s for s in core_symbols if re.search(r'\b' + s + r'\b', txt)]
        if used and 'import QuarkBoxCore' not in txt:
            errors.append(f'{rel}: uses QuarkBoxCore types {used[:4]} without `import QuarkBoxCore`')

    # Verify Package.swift / project.yml / build-macos.sh wiring
    pkg_mac = open(os.path.join(root, 'macos', 'Package.swift'), encoding='utf-8').read()
    if '../apple-core' not in pkg_mac or 'QuarkBoxCore' not in pkg_mac:
        errors.append('macos/Package.swift missing ../apple-core QuarkBoxCore dependency')
    proj_ios = open(os.path.join(root, 'ios', 'project.yml'), encoding='utf-8').read()
    if '../apple-core' not in proj_ios or 'QuarkBoxCore' not in proj_ios:
        errors.append('ios/project.yml missing ../apple-core QuarkBoxCore package dependency')
    build_mac = open(os.path.join(root, 'macos', 'build-macos.sh'), encoding='utf-8').read()
    if '*.bundle' not in build_mac:
        errors.append('macos/build-macos.sh missing SwiftPM resource *.bundle copy step')

    # Verify SharedRules safety (no fatal Bundle.module call)
    sr_txt = open(os.path.join(core_dir, 'SharedRules.swift'), encoding='utf-8').read()
    if 'Bundle.module' in sr_txt:
        errors.append('SharedRules.swift must not call Bundle.module directly (risks fatalError when unbundled)')

    # Verify external player button absent from PlayerViewIOS.swift top bar
    pv_ios = open(os.path.join(root, 'ios', 'Sources', 'App', 'PlayerViewIOS.swift'), encoding='utf-8').read()
    top_bar = ''
    if '// Top Bar' in pv_ios and '// Bottom Bar' in pv_ios:
        top_bar = pv_ios.split('// Top Bar', 1)[1].split('// Bottom Bar', 1)[0]
    if 'arrow.up.forward.app' in top_bar or '外部播' in top_bar:
        errors.append('ios PlayerViewIOS.swift top bar still contains external player button')

    # Check shared rules JSON parity
    rules_root = json.load(open(os.path.join(root, 'shared', 'rules.json'), encoding='utf-8'))
    rules_apple = json.load(open(os.path.join(core_dir, 'Resources', 'rules.json'), encoding='utf-8'))
    if rules_root != rules_apple:
        errors.append('apple-core/Sources/QuarkBoxCore/Resources/rules.json differs from shared/rules.json')

    return errors


if __name__ == '__main__':
    repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
    all_errors = []

    _, core_errs = check_swift_dir(repo_root, os.path.join('apple-core', 'Sources', 'QuarkBoxCore'), 'QuarkBoxCore', forbid_macos=True, forbid_uikit=True)
    _, ios_errs = check_swift_dir(repo_root, os.path.join('ios', 'Sources'), 'iOS', forbid_macos=True)
    _, mac_errs = check_swift_dir(repo_root, os.path.join('macos', 'Sources', 'QuarkBox'), 'macOS', forbid_macos=False)
    all_errors.extend(core_errs + ios_errs + mac_errs)
    all_errors.extend(check_cross_module_core(repo_root))

    for plist in [os.path.join(repo_root, 'ios', 'Info.plist'), os.path.join(repo_root, 'macos', 'Resources', 'Info.plist')]:
        if os.path.exists(plist):
            try:
                ET.parse(plist)
                print(f'{os.path.relpath(plist, repo_root)}: valid XML')
            except Exception as e:
                all_errors.append(f'{os.path.relpath(plist, repo_root)} XML error: {e}')

    for text_path in [
        os.path.join(repo_root, 'apple-core', 'Package.swift'),
        os.path.join(repo_root, 'macos', 'Package.swift'),
        os.path.join(repo_root, 'macos', 'build-macos.sh'),
        os.path.join(repo_root, 'ios', 'build-ios.sh'),
        os.path.join(repo_root, 'ios', 'project.yml'),
    ]:
        if os.path.exists(text_path):
            if b'\r\n' in open(text_path, 'rb').read():
                all_errors.append(f'CRLF in {os.path.relpath(text_path, repo_root)}')

    print(f'Apple static + QuarkBoxCore visibility checks: {len(all_errors)} errors')
    for e in all_errors:
        print('  [ERROR]', e)
    if all_errors:
        raise SystemExit(1)
    print('[PASS] All Apple Swift static & QuarkBoxCore cross-module checks passed!')
