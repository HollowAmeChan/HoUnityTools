"""Run an isolated Unity character inspection, plan, or candidate + cold reload."""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

from character_revision import asset, digest, project, read, read_selection, receipt, require, save, validate_id


def templates(root, install):
    """Only add the three editor templates. Refuse an old or locally modified probe."""
    editor = root/'Assets/Editor'
    require(editor.resolve()==editor, 'Editor path must not be linked')
    todo = []
    for name in ('HoRevisionMesh', 'HoRevisionProbe', 'HoRevisionTrial'):
        src = Path(__file__).with_name(name+'.cs.txt')
        dest = editor/(name+'.cs')
        require(dest.resolve()==dest and src.is_file(), 'Check probe files and paths')
        if dest.exists():
            require(digest(src)==digest(dest), 'Use a new sandbox for a different probe: '+name)
        else:
            require(install and not dest.with_suffix('.cs.meta').exists(), 'Missing or orphaned probe: '+name)
            todo.append((src,dest))
    if todo:
        editor.mkdir(exist_ok=True)
        for src,dest in todo:
            with dest.open('xb') as f:
                f.write(src.read_bytes())


def ensure_folder(p):
    require(p.resolve()==p, 'Linked output: '+str(p))


def export(path, out):
    require(path.resolve(strict=True)==path, 'Linked trial record')
    with (out/path.name).open('xb') as f:
        f.write(path.read_bytes())


def run(a):
    root = project(a.sandbox)
    exe = a.unity.resolve(strict=True)
    out = a.out.resolve()
    require(exe.is_file() and exe.name.casefold() in ('unity.exe','unity'), 'Choose the Unity editor executable')
    require(not (root/'Temp/UnityLockfile').exists(), 'The disposable project appears to be open')
    require(not out.is_relative_to(root) and not out.exists(), 'Choose a fresh folder outside the project')
    for subdir in ('Library/HoRevisions','Assets/HoRevisionChecks'):
        ensure_folder(root/subdir)
    if a.command=='inspect':
        validate_id(a.id)
        model = asset(root,a.actor)
        require(model.suffix.lower() in ('.prefab','.fbx'), 'Expected a prefab or model')
        trial = a.id
        args = ['-hoId',trial,'-hoActor',model.relative_to(root).as_posix()]
    else:
        job = a.request.resolve(strict=True)
        require(not job.is_relative_to(root), 'Use a request outside the sandbox')
        cfg = read_selection(root,job)
        trial = cfg['id']
        args = ['-hoRequest',str(job)]
    folder = root/'Library/HoRevisions'/trial
    ensure_folder(folder)
    require(not (root/'Assets/HoRevisionChecks'/trial).exists(), 'Use a fresh trial ID')
    proposal = folder/'plan.json'
    if a.command=='test':
        ensure_folder(proposal)
        require(digest(proposal)==a.plan_sha256 and not (folder/'session.txt').exists(),
                'Use the reviewed plan digest and a fresh trial')
        plan = read(proposal)
        require(plan['ready'] is True and plan['disposition']=='source' and plan['requestHash']==digest(job),
                'Changed request or blocked plan')
        args += ['-hoPlan',a.plan_sha256]
    else:
        require(not folder.exists(), 'Use a fresh trial ID')
    out.mkdir(parents=True)
    templates(root,a.command!='test')

    def invoke(method):
        log = out/(method+'.log')
        command = [str(exe),'-batchmode','-nographics','-quit','-projectPath',str(root),
                   '-logFile',str(log),'-executeMethod','HoRevisionProbe.'+method,*args]
        opts = {}
        if os.name=='nt':
            opts['startupinfo'] = info = subprocess.STARTUPINFO()
            info.dwFlags |= subprocess.STARTF_USESHOWWINDOW
            info.wShowWindow = subprocess.SW_HIDE
        result = subprocess.run(command, **opts)
        require(result.returncode==0, f'Unity failed ({result.returncode}). Inspect {log} and {folder}')

    if a.command=='inspect':
        invoke('Inspect')
        file = folder/'inventory.json'
        export(file,out)
        return dict(file=str(out/file.name),renderers=len(read(file)['renderers']))
    if a.command=='plan':
        try:
            invoke('Plan')
        finally:
            if proposal.is_file():
                export(proposal,out)
        plan = read(proposal)
        require(plan['ready'] is True and plan['requestHash']==digest(job),'Review the blocked plan')
        return dict(file=str(out/proposal.name),planSha256=digest(proposal),disposition=plan['disposition'],
                    currentAsBase=cfg['basis']==cfg['current'],renderer=cfg['renderer'],operation=cfg['operation'])
    invoke('Try')
    export(folder/'candidate.json',out)
    invoke('Verify')
    export(folder/'verified.json',out)
    export(proposal,out)
    report = receipt(root,job,a.plan_sha256)
    save(out/'receipt.json',report)
    return dict(file=str(out/'receipt.json'),candidate=report['candidate'],restore=report['restore'])


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__,allow_abbrev=False)
    modes = parser.add_subparsers(dest='command',required=True)
    for phase in ('inspect','plan','test'):
        p = modes.add_parser(phase,allow_abbrev=False)
        p.add_argument('--sandbox',type=Path,required=True,help='Disposable copy only. This adds editor probes.')
        p.add_argument('--unity',type=Path,required=True)
        p.add_argument('--out',type=Path,required=True,help='New external directory for logs and records')
        if phase=='inspect':
            p.add_argument('--id',required=True)
            p.add_argument('--actor',required=True)
        else:
            p.add_argument('--request',type=Path,required=True)
            if phase=='test':
                p.add_argument('--plan-sha256',required=True)
    a = parser.parse_args(argv)
    try:
        print(json.dumps(dict(ok=True,**run(a)),ensure_ascii=False))
        return 0
    except (OSError,ValueError,KeyError,TypeError,AttributeError,IndexError,OverflowError) as exc:
        print(json.dumps(dict(ok=False,error=str(exc)),ensure_ascii=False))
        return 1


if __name__=='__main__':
    sys.exit(main())
