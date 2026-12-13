#!/usr/bin/env python3
"""Génère les .meta manquants sous unity/Assets (sessions sans éditeur Unity).

Les GUID sont DÉTERMINISTES (uuid5 du chemin relatif) : deux sessions qui
lancent ce script sur le même fichier obtiennent le même GUID, donc pas de
conflit de merge et des références de scène stables.

Types gérés : dossiers, .cs, .asmdef, .asmref, .shader, .hlsl, .md, .json, .txt.
Les autres (.glb, textures…) sont laissés à l'éditeur, qui crée leur .meta
à l'import (aucun script n'y fait référence par GUID).

Usage : python3 unity/tools/gen_meta.py   (idempotent, ne touche pas aux .meta existants)
"""
import os
import sys
import uuid

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
ASSETS = os.path.join(ROOT, 'Assets')
NS = uuid.UUID('6f1c1d2e-9a57-4c1b-9d0e-60a1e5c0ffee')

TAIL = "  userData: \n  assetBundleName: \n  assetBundleVariant: \n"

TEMPLATES = {
    'folder': "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n" + TAIL,
    '.cs': ("MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n"
            "  executionOrder: 0\n  icon: {instanceID: 0}\n" + TAIL),
    '.asmdef': "AssemblyDefinitionImporter:\n  externalObjects: {}\n" + TAIL,
    '.asmref': "AssemblyDefinitionReferenceImporter:\n  externalObjects: {}\n" + TAIL,
    '.shader': ("ShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n"
                "  nonModifiableTextures: []\n  preprocessorOverride: 0\n" + TAIL),
    '.hlsl': "ShaderIncludeImporter:\n  externalObjects: {}\n" + TAIL,
    '.md': "TextScriptImporter:\n  externalObjects: {}\n" + TAIL,
    '.json': "TextScriptImporter:\n  externalObjects: {}\n" + TAIL,
    '.txt': "TextScriptImporter:\n  externalObjects: {}\n" + TAIL,
}


def guid_for(rel):
    return uuid.uuid5(NS, 'gomies:' + rel.replace(os.sep, '/')).hex


def write_meta(path, kind):
    meta = path + '.meta'
    if os.path.exists(meta) or kind not in TEMPLATES:
        return False
    rel = os.path.relpath(path, ROOT)
    with open(meta, 'w', newline='\n') as f:
        f.write('fileFormatVersion: 2\nguid: %s\n' % guid_for(rel) + TEMPLATES[kind])
    return True


def main():
    created = 0
    for dirpath, dirnames, filenames in os.walk(ASSETS):
        dirnames[:] = [d for d in dirnames if not d.startswith('.') and not d.endswith('~')]
        for d in dirnames:
            created += write_meta(os.path.join(dirpath, d), 'folder')
        for fn in filenames:
            if fn.endswith('.meta') or fn.startswith('.'):
                continue
            created += write_meta(os.path.join(dirpath, fn), os.path.splitext(fn)[1].lower())
    print('%d .meta créés' % created)
    return 0


if __name__ == '__main__':
    sys.exit(main())
