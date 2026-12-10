"""Reproducible build: run with the Python venv containing pinned OCP and PyInstaller."""
from pathlib import Path
import importlib.util
from PyInstaller.utils.hooks import collect_dynamic_libs

site=Path(importlib.util.find_spec('OCP').origin).parent.parent
root=Path(SPECPATH)
binaries=collect_dynamic_libs('OCP')
binaries.extend([(str(site/'cadquery_ocp.libs'),'cadquery_ocp.libs'),(str(site/'vtk.libs'),'vtk.libs')])
a=Analysis([str(root/'occt_worker.py')],pathex=[],binaries=binaries,datas=[],hiddenimports=[],hookspath=[],runtime_hooks=[],excludes=['matplotlib','vtk','vtkmodules'],noarchive=False)
pyz=PYZ(a.pure)
exe=EXE(pyz,a.scripts,[],exclude_binaries=True,name='CroquizadorCad',console=True,strip=False,upx=False)
coll=COLLECT(exe,a.binaries,a.datas,strip=False,upx=False,name='CroquizadorCad')
