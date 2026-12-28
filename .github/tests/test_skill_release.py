"""Exercise standalone skill installation and its relationship to the UPM release."""

import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import tarfile
import tempfile
import unittest
import zipfile


ROOT = Path(__file__).resolve().parents[2]
VERSION = "20261228-123456"
COMMIT = "a" * 40


def load(path):
    spec = importlib.util.spec_from_file_location(path.stem, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


release = load(ROOT / ".github/scripts/build_release.py")


class SkillReleaseTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.git("init", "-q")
        self.config = {"repository": "org/Demo", "packages": [{"path": "."}]}
        self.put(".github/release-config.json", json.dumps(self.config))
        self.put("package.json", '{"name":"com.hoshader.urp-extension","version":"1.2.3"}')
        self.put("version_info.json", '{"version":"dev"}')
        self.put("version_info.json.meta", "guid: " + "1" * 32)
        self.put("Documentation~/guide.md", "# Read me")
        self.git("add", ".")

    def put(self, path, value):
        f = self.root / path
        f.parent.mkdir(parents=True, exist_ok=True)
        f.write_text(value, encoding="utf-8")

    def git(self, *args):
        subprocess.run(["git", "-C", str(self.root), *args], check=True, capture_output=True)

    def add_skills(self):
        for name in ("alpha", "beta"):
            root = ".agents/skills/" + name + "/"
            self.put(root + "SKILL.md", f"---\nname: {name}\ndescription: 测试技能\n---\n"
                     "[脚本](scripts/tool.py)\n[指南](../../../Documentation~/guide.md#read-me)\n"
                     "[More](references/notes.md)\n")
            self.put(root + "references/notes.md", "[More](../scripts/tool.py)\n[Beta](../../beta/SKILL.md)\n")
            self.put(root + "scripts/tool.py", "print(1)")
            self.put(root + "agents/openai.yaml", "interface:\n  display_name: Demo\n")
            self.put(root + "scripts/__pycache__/private.pyc", "private")
            self.put(root + ".env", "private")
        self.git("add", "-f", ".agents")

    def test_copy_one_skill_from_release(self):
        self.add_skills()
        self.put(".agents/skills/alpha/scripts/tool.py", "local-only edit")
        self.put(".agents/skills/alpha/scripts/private.py", "untracked")
        self.put("Demo-Skills-v20261227-090000.zip", "previous dry run")
        first = release.build(self.root, self.root / "first", VERSION, COMMIT, worktree=True)
        second = release.build(self.root, self.root / "second", VERSION, COMMIT)
        bundle = first["skills"]
        self.assertEqual(bundle, second["skills"])
        self.assertEqual(bundle["file"], f"Demo-Skills-v{VERSION}.zip")
        folder = self.root / "first"
        self.assertEqual(json.loads((folder / "release-manifest.json").read_bytes())["skills"], bundle)
        self.assertIn(f"https://github.com/org/Demo/releases/download/v{VERSION}/{bundle['file']}",
                      (folder / "RELEASE_NOTES.md").read_text(encoding="utf-8"))
        digest = hashlib.sha256((folder / bundle["file"]).read_bytes()).hexdigest()
        self.assertIn(f"{digest}  {bundle['file']}", (folder / "SHA256SUMS.txt").read_text().splitlines())
        with tarfile.open(folder / first["packages"][0]["artifacts"][0]["file"]) as archive:
            self.assertFalse(any(".agents" in p or p.endswith(".zip") for p in archive.getnames()))
            self.assertNotIn("skills", json.load(archive.extractfile("package/version_info.json")))
        with zipfile.ZipFile(folder / bundle["file"]) as z:
            self.assertFalse(any("private" in p or ".env" in p for p in z.namelist()))
            self.assertEqual([s["name"] for s in json.loads(z.read("manifest.json"))["skills"]], ["alpha", "beta"])
            dest = self.root / "Project/.agents/skills"
            z.extractall(dest, [p for p in z.namelist() if p.startswith("alpha/")])
        skill = dest / "alpha"
        source = f"https://github.com/org/Demo/blob/{COMMIT}/"
        self.assertIn(source + "Documentation~/guide.md#read-me", (skill / "SKILL.md").read_text("utf-8"))
        notes = (skill / "references/notes.md").read_text("utf-8")
        self.assertIn(source + ".agents/skills/beta/SKILL.md", notes)
        self.assertIn("(../scripts/tool.py)", notes)
        self.assertEqual((skill / "scripts/tool.py").read_text(), "print(1)")
        self.assertTrue((skill / "agents/openai.yaml").exists())
        corrupted = dict(first, commit="b" * 40)
        with self.assertRaisesRegex(ValueError, "source metadata"):
            release.skills_release.verify(folder, corrupted)
        (folder / bundle["file"]).write_bytes(b"corrupt")
        with self.assertRaisesRegex(ValueError, "checksum"):
            release.skills_release.verify(folder, first)

    def test_broken_resources_are_not_published(self):
        self.add_skills()
        self.git("rm", "-q", "--cached", ".agents/skills/alpha/scripts/tool.py")
        with self.assertRaisesRegex(ValueError, "Missing skill resource"):
            release.build(self.root, self.root / "broken", VERSION, COMMIT)
        self.put(".agents/skills/alpha/SKILL.md", "---\nname: other\ndescription: test\n---\n")
        self.git("add", ".agents")
        with self.assertRaisesRegex(ValueError, "invalid skill metadata"):
            release.build(self.root, self.root / "mismatch", VERSION, COMMIT)

    def test_symlinks_are_rejected_even_without_symlink_privileges(self):
        self.add_skills()
        # Represent a Git symlink directly in the temporary index.
        path = ".agents/skills/alpha/scripts/tool.py"
        oid = subprocess.check_output(["git", "-C", str(self.root), "rev-parse", ":" + path]).decode().strip()
        self.git("update-index", "--cacheinfo", "120000," + oid + "," + path)
        with self.assertRaisesRegex(ValueError, "regular tracked file"):
            list(release.skills_release.tracked_files(self.root))

    def test_portable_links_leave_literal_examples_untouched(self):
        literal = "`[example](missing)`\n```html\n<a href=\"missing\">title</a>\n```\n"
        guide = "[ref]: <../../../Documentation~/my guide.md#abc>\n"
        text = release.skills_release.portable_markdown(
            "demo/SKILL.md", (literal + guide).encode(), "org/Demo", COMMIT, set()).decode()
        self.assertEqual(text, literal + f"[ref]: https://github.com/org/Demo/blob/{COMMIT}/Documentation~/my%20guide.md#abc\n")

    def test_current_collection_and_publication(self):
        manifest = dict(repository=json.loads((ROOT / ".github/release-config.json").read_bytes())["repository"],
                        release_tag="v" + VERSION, built_at="2026-12-28T12:34:56Z", commit=COMMIT)
        with tempfile.TemporaryDirectory() as tmp:
            bundle = release.skills_release.build(ROOT, Path(tmp), manifest)
            self.assertTrue(bundle)
            release.skills_release.verify(Path(tmp), dict(manifest, skills=bundle))
            with zipfile.ZipFile(Path(tmp) / bundle["file"]) as z:
                for entry in bundle["entries"]:
                    self.assertIn(entry["name"] + "/agents/openai.yaml", z.namelist())
        workflow = (ROOT / ".github/workflows/release.yml").read_text(encoding="utf-8")
        self.assertIn('skills=(_dist/*-Skills-"$RELEASE_TAG".zip)', workflow)
        self.assertIn('"${installers[@]}" "${skills[@]}"', workflow)
