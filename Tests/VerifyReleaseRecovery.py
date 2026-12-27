"""Exercise the staged Windows build in a disposable home before promoting its ZIP."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

TESTS = Path(__file__).resolve().parent
EXE = 'Celesphonia Portable Switcher.exe'
PAGES = {'Play', 'Files', 'English', 'Local TL', 'Install', 'Saves', 'Help'}


def read_pass(path):
    report = json.loads(path.read_text('utf-8-sig'))
    if report['status'] != 'PASS':
        raise RuntimeError(f'{path.name} failed')
    return report


def verify(archive):
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    extracted = read_pass(TESTS/'extracted-release-check.json')
    if extracted['archiveHash'] != digest:
        raise RuntimeError('Stale extraction check')
    cases = {}
    for row in extracted['cases']:
        if row['status'] == 'PASS':
            cases.setdefault(row['version'], set()).add(row['case'])
    checks = []
    with tempfile.TemporaryDirectory(prefix='Celesphonia-Update-QA-') as folder:
        home = Path(folder)
        exe = home/EXE
        with zipfile.ZipFile(archive) as package:
            names = package.namelist()
            if len(names) != len(set(n.casefold() for n in names)) or len(names) > 60:
                raise RuntimeError('Duplicate paths or legacy updater limit exceeded')
            # This verifier opens only the launcher. The packager already checks
            # every companion file and the exact path allowlist before promotion.
            package.extract(EXE, home)
            recipes = json.loads(package.read('mod-recipes.json'))['Recipes']
            latest = max((r for r in recipes if r['Id'].startswith('three-in-one-')), key=lambda r:r.get('SaveGeneration') or 0)
            for ident in [latest['Id']] + [r['Id'] for r in recipes if r['Id'].startswith('maple-')]:
                if len(cases.get(ident, ())) < 6:
                    raise RuntimeError('Missing extraction and repair cases for '+ident)
        binary = exe.read_bytes()
        launcher = hashlib.sha256(binary).hexdigest()
        if (TESTS.parent/'LocalTranslationRuntime.js').read_bytes() not in binary:
            raise RuntimeError('Stale Local TL runtime')
        for layout in ('launcher-ui-review', 'launcher-first-run-review'):
            ui = read_pass(TESTS/layout/'layout-check.json')
            if (ui['launcherHash'] != launcher or {p['page'] for p in ui['pages']} != PAGES
                    or not all(ui[k] for k in ('smallScreenScrolling', 'allPageButtonsReachable',
                                              'buttonCaptionFits', 'buttonOverlapChecks', 'settingsBytesPreserved'))):
                raise RuntimeError('Incomplete or stale native layout check for '+layout)
            checks.append(layout)

        def run(*args):
            subprocess.run(args, cwd=home, check=True, timeout=120)

        def cli(name, *args):
            output = home/(name+'.json')
            run(exe, '--'+name, *args, output)
            report = read_pass(output)
            checks.append(name)
            return report

        version = cli('test-launcher-update', archive)['version']
        cli('test-launcher-defaults')
        cli('test-launcher-apply', archive)
        cli('menu-test')
        run('node', TESTS/'LocalResumeRegression.js', exe)
        run('node', TESTS/'ModelPlaceholderProof.js', TESTS.parent/'EnglishRuntime.js')
        checks.extend(['local-resume', 'placeholder-guards'])
        compiler = Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        (home/'disposable-recovery-fixture.marker').touch()
        for name in ('FreshOriginalProof', 'ModelSafetyProof', 'RunListFixture', 'NotesReaderSmoke', 'RecoveryFixture'):
            probe = home/(name+'.exe')
            run(compiler, '/nologo', '/codepage:65001', '/target:exe', '/r:'+str(exe),
                '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll',
                '/out:'+str(probe), TESTS/(name+'.cs'))
            if name in ('ModelSafetyProof', 'NotesReaderSmoke'):
                report = home/(name+'.json')
                run(probe, exe, report)
                read_pass(report)
            else:
                run(probe)
            checks.append(name)
    receipt = dict(status='PASS', version=version, sha256=digest, launcherHash=launcher,
                   checks=checks, extractedCases={k:len(v) for k,v in cases.items()})
    (TESTS/'release-check.json').write_text(json.dumps(receipt, indent=2)+'\n', encoding='utf8')
    print('Verified launcher recovery and UI for '+version, flush=True)


if __name__ == '__main__':
    verify(Path(sys.argv[1]).resolve())
