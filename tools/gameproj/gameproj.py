#!/usr/bin/env python3
"""gameproj: an SDK-style project for a game whose project file is in the old MSBuild format
(Visual Studio / MonoGame 3.x installer projects, which import MonoGame's targets from the
installer and target .NET Framework).

The game is not changed: the new project compiles the game's own source files (its
<Compile> items, in its directory) with its assembly name and the defines of the chosen
configuration, against the runtime's framework (framework/xna) or, for reference runs, against
real MonoGame 3.8 DesktopGL with tests/reference (an entry point that adds the reference
harness to the game's Game class, so the game's Program stays as it is).

  gameproj.py <game.csproj> <out.csproj> [--config Release|Debug] [--content-mgcb <Content.mgcb>]
  gameproj.py --assembly-name <game.csproj>

<game.csproj> may be a glob pattern (project names with spaces, which make cannot pass).
--content-mgcb: the content of the reference build (XNA games: made by contentproj.py).
--api-reference <MonoGame.Framework.dll>: compile against this MonoGame instead of framework/xna
  (for games with libraries built against MonoGame).
--files-out <file>: list the files the project copies to its output ("abs;relative" lines),
  for xnapipe --files.
"""
import glob
import os
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))


def strip_ns(tree):
    for e in tree.iter():
        if '}' in e.tag:
            e.tag = e.tag.split('}', 1)[1]
    return tree


def resolve(project):
    if os.path.exists(project):
        return project
    found = glob.glob(project)
    if len(found) != 1:
        raise SystemExit('gameproj: ' + project + ' matches ' + str(len(found)) + ' files')
    return found[0]


def read(project):
    tree = strip_ns(ET.parse(project))
    return tree.getroot()


def assembly_name(root, project):
    for e in root.iter('AssemblyName'):
        if e.text:
            return e.text.strip()
    return os.path.splitext(os.path.basename(project))[0]


def defines(root, config):
    for group in root.iter('PropertyGroup'):
        cond = group.get('Condition', '')
        if config + '|' in cond.replace(' ', ''):
            d = group.find('DefineConstants')
            if d is not None and d.text:
                return d.text.strip()
    return 'TRACE' if config == 'Release' else 'DEBUG;TRACE'


def compile_items(root, base):
    items = []
    for e in root.iter('Compile'):
        inc = e.get('Include')
        if inc:
            items.append(os.path.normpath(os.path.join(base, inc.replace('\\', '/'))))
    if not items and root.get('Sdk'):
        # SDK-style project: every .cs below the project, except build output
        for dirpath, dirnames, filenames in os.walk(base):
            dirnames[:] = [d for d in dirnames if d.lower() not in ('bin', 'obj', '.vs', '.git')]
            items.extend(os.path.normpath(os.path.join(dirpath, f)) for f in sorted(filenames) if f.endswith('.cs'))
        removed = set()
        for e in root.iter('Compile'):
            rem = e.get('Remove')
            if rem:
                removed.add(os.path.normpath(os.path.join(base, rem.replace('\\', '/'))))
        items = [i for i in items if i not in removed]
    return items


def project_references(root, base):
    """Projects the project references (<ProjectReference>), resolved to paths."""
    found = []
    for e in root.iter('ProjectReference'):
        inc = e.get('Include')
        if inc:
            path = os.path.normpath(os.path.join(base, inc.replace('\\', '/')))
            if os.path.exists(path):
                found.append(path)
    return found


def all_compile_items(project, seen=None):
    """The project's <Compile> items and those of the projects it references (compiled into
    one assembly: XNA samples keep their runtime types in a library project). The assembly
    attributes of referenced projects (Properties/AssemblyInfo.cs) are left out."""
    seen = seen if seen is not None else set()
    project = os.path.abspath(project)
    if project in seen:
        return []
    seen.add(project)
    root = read(project)
    base = os.path.dirname(project)
    items = compile_items(root, base)
    for ref in project_references(root, base):
        if not ref.lower().endswith('.csproj'):   # content projects (.contentproj) hold no code
            continue
        items += [i for i in all_compile_items(ref, seen)
                  if os.path.basename(i) != 'AssemblyInfo.cs' and i.lower().endswith('.cs')]
    return items


def references(root, base):
    """Third-party assemblies (<Reference> with a HintPath), not MonoGame or the BCL."""
    refs = []
    for e in root.iter('Reference'):
        hint = e.find('HintPath')
        name = e.get('Include', '').split(',')[0]
        if hint is None or not hint.text or name.startswith('MonoGame.Framework') or 'MonoGameInstallDirectory' in hint.text:
            continue
        if name in ('OpenTK', 'NVorbis', 'Tao.Sdl', 'SDL2-CS'):   # MonoGame's own dependencies
            continue
        path = os.path.normpath(os.path.join(base, hint.text.replace('\\', '/')))
        if os.path.exists(path):
            refs.append((name, path))
    return refs


SKIP_COPY = ('.xnb', '.contentproj', '.config', '.dll', '.ico', '.exe', '.pdb')


def copied_files(root, base):
    """Files the project copies to its output (<Content>/<None> with CopyToOutputDirectory),
    which the game opens with File/TitleContainer: (absolute path, path relative to the
    project). XNBs, projects and MonoGame's own files are left out."""
    files = []
    for e in root.iter():
        include = e.get('Include') or e.get('Update')   # SDK projects: <None Update="...">
        if e.tag not in ('Content', 'None') or include is None:
            continue
        copy = e.find('CopyToOutputDirectory')
        if copy is None or copy.text in (None, 'Never'):
            continue
        rel = include.replace('\\', '/')
        if rel.lower().endswith(SKIP_COPY):
            continue
        path = os.path.join(base, rel)
        if os.path.exists(path):
            files.append((path, rel))
    return files


def content_projects(root, base):
    """The game's Content.mgcb files (for the reference build, which needs MonoGame's XNBs)."""
    found = []
    for e in root.iter('MonoGameContentReference'):
        inc = e.get('Include')
        if inc:
            found.append(os.path.normpath(os.path.join(base, inc.replace('\\', '/'))))
    if not found and os.path.exists(os.path.join(base, 'Content', 'Content.mgcb')):
        found.append(os.path.join(base, 'Content', 'Content.mgcb'))
    return found


def esc(s):
    return s.replace('&', '&amp;').replace('<', '&lt;').replace('"', '&quot;')


def generate(project, out, config, content_mgcb=None, api_reference=None, files_out=None):
    project = os.path.abspath(resolve(project))
    base = os.path.dirname(project)
    root = read(project)
    out_dir = os.path.dirname(os.path.abspath(out))
    rel = lambda p: os.path.relpath(p, out_dir)
    lines = [
        '<Project Sdk="Microsoft.NET.Sdk">',
        '  <!-- Generated by tools/gameproj/gameproj.py from',
        '       ' + esc(os.path.relpath(project, ROOT)) + ' (' + config + '). Do not edit. -->',
        '  <PropertyGroup>',
        '    <OutputType>Exe</OutputType>',
        '    <TargetFramework>net8.0</TargetFramework>',
        '    <AssemblyName>' + esc(assembly_name(root, project)) + '</AssemblyName>',
        '    <DefineConstants>' + esc(defines(root, config)) + '</DefineConstants>',
        '    <EnableDefaultItems>false</EnableDefaultItems>',
        '    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>',
        '    <Nullable>disable</Nullable>',
        '    <ImplicitUsings>disable</ImplicitUsings>',
        '    <LangVersion>latest</LangVersion>',
        '    <Optimize>' + ('true' if config == 'Release' else 'false') + '</Optimize>',
        '    <NoWarn>$(NoWarn);CS0162;CS0168;CS0169;CS0219;CS0414;CS0649;CS1998;CA1416</NoWarn>',
        '    <BaseIntermediateOutputPath>obj/</BaseIntermediateOutputPath>',
        '  </PropertyGroup>',
        '  <ItemGroup>',
    ]
    for item in all_compile_items(project):
        lines.append('    <Compile Include="' + esc(rel(item)) + '" />')
    lines.append('  </ItemGroup>')
    refs = references(root, base)
    if refs:
        lines.append('  <ItemGroup>')
        for name, path in refs:
            lines.append('    <Reference Include="' + esc(name) + '"><HintPath>' + esc(rel(path)) + '</HintPath></Reference>')
        lines.append('  </ItemGroup>')
    copied = copied_files(root, base)
    if files_out:
        os.makedirs(os.path.dirname(os.path.abspath(files_out)), exist_ok=True)
        with open(files_out, 'w') as f:
            for path, name in copied:
                f.write(path + ';' + name + '\n')
    if copied:
        lines.append("  <ItemGroup Condition=\"'$(Reference)' == 'MonoGame'\">")
        for path, name in copied:
            lines.append('    <None Include="' + esc(rel(path)) + '" Link="' + esc(name) + '" CopyToOutputDirectory="PreserveNewest" />')
        lines.append('  </ItemGroup>')
    # Libraries built against MonoGame (Farseer, ...) take MonoGame's types: such a game is
    # compiled against the MonoGame version it was written for (--api-reference); mgrtlink then
    # maps MonoGame's types to framework/xna by name, as for every game.
    if api_reference:
        framework_ref = '    <Reference Include="MonoGame.Framework"><HintPath>' + esc(rel(os.path.abspath(api_reference))) + '</HintPath></Reference>'
    else:
        framework_ref = '    <ProjectReference Include="' + esc(rel(os.path.join(ROOT, 'framework/xna/Mgrt.Framework.csproj'))) + '" />'
    lines += [
        "  <ItemGroup Condition=\"'$(Reference)' != 'MonoGame'\">",
        framework_ref,
        '  </ItemGroup>',
        "  <PropertyGroup Condition=\"'$(Reference)' == 'MonoGame'\">",
        '    <StartupObject>Mgrt.Reference.ReferenceMain</StartupObject>',
        '  </PropertyGroup>',
        "  <ItemGroup Condition=\"'$(Reference)' == 'MonoGame'\">",
        '    <PackageReference Include="MonoGame.Framework.DesktopGL" Version="3.8.1.303" />',
        '    <PackageReference Include="MonoGame.Content.Builder.Task" Version="3.8.1.303" />',
    ] + ['    <MonoGameContentReference Include="' + esc(rel(c)) + '" />'
         for c in ([os.path.abspath(content_mgcb)] if content_mgcb else content_projects(root, base))] + [
        '    <Compile Include="' + esc(rel(os.path.join(ROOT, 'tests/reference/ReferenceHarness.cs'))) + '" />',
        '    <Compile Include="' + esc(rel(os.path.join(ROOT, 'tests/reference/ReferenceMain.cs'))) + '" />',
        '  </ItemGroup>',
        '</Project>',
    ]
    os.makedirs(out_dir, exist_ok=True)
    text = '\n'.join(lines) + '\n'
    if not os.path.exists(out) or open(out).read() != text:
        with open(out, 'w') as f:
            f.write(text)


def main(argv):
    if len(argv) == 3 and argv[1] == '--assembly-name':
        print(assembly_name(read(resolve(argv[2])), resolve(argv[2])))
        return 0
    if len(argv) < 3:
        print(__doc__, file=sys.stderr)
        return 2
    config = 'Release'
    if '--config' in argv:
        config = argv[argv.index('--config') + 1]
    opt = lambda name: argv[argv.index(name) + 1] if name in argv else None
    generate(argv[1], argv[2], config, opt('--content-mgcb'), opt('--api-reference'), opt('--files-out'))
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
