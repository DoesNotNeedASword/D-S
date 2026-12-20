"""Stage validated UnitPipeline sources, or check the project copy without any writes."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

HERE = Path(__file__).resolve().parent
SOURCE = HERE / "Source"
ART = HERE.parents[1] / "Assets/Prototype/Resources/Wolf/Art"
CAMP = ("GoblinChest", "GoblinHut", "GoblinTent")
SUPPLIED = {"Wolf": ("Wolf/12000", "Unit"), "Dagger": ("Dagger", "Dagger"),
            "Longsword": ("SwordAuto", "Sword")}


def read(file):
    return json.loads(file.read_text(encoding="utf-8-sig"))


def check(name, report, png, glb):
    if report["status"] != "PASS":
        raise ValueError(f"{name} {report['status']} {report.get('review')}")
    for file, key in ((png, "input_sha256"), (glb, "source_sha256")):
        if hashlib.sha256(file.read_bytes()).hexdigest() != report[key]:
            raise ValueError(f"{name}: {file.name} does not match {key}")
    print(name, "PASS", report["profile"], "PNG and GLB hashes verified")


def stage_batch(batch, files):
    results = read(batch / "batch.json")
    if results["FAILED"] or results["REVIEW"]:
        raise ValueError("Check batch.json before staging")
    for name in CAMP:
        job = next(row for row in results["items"] if row["input"] == name + ".png")
        run = batch / job["folder"]
        report = run / "report.json"
        check(name, read(report), HERE / "Reference" / (name + ".png"), run / "source.glb")
        files[run / "source.glb"] = SOURCE / (name + ".glb")
        files[report] = SOURCE / (name + ".json")
        files[run / "results" / (name + ".blend")] = SOURCE / (name + ".blend")


def stage_supplied(outputs, files):
    examples = outputs / "UnitPipeline/examples"
    for name, (folder, stem) in SUPPLIED.items():
        path = outputs / folder
        report = read(path / "report.json")
        png = examples / report["input"]
        check(name, report, png, png.with_suffix(".glb"))
        files[path / "report.json"] = SOURCE / (name + ".json")
        files[path / (stem + ".blend")] = SOURCE / (name + ".blend")
    for asset in ("Unit.fbx", "Texture_0.png"):
        files[outputs / "Wolf/12000" / asset] = ART / asset


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--batch", type=Path, help="Directory with batch.json and all three camp jobs")
    parser.add_argument("--outputs", type=Path, help="Directory with UnitPipeline, Wolf, SwordAuto, Dagger")
    parser.add_argument("--write", action="store_true", help="Replace the specified project sources")
    args = parser.parse_args()
    files = {}
    if args.batch:
        stage_batch(args.batch, files)
    else:
        for name in CAMP:
            check(name, read(SOURCE / (name + ".json")), HERE / "Reference" / (name + ".png"),
                  SOURCE / (name + ".glb"))
    if args.outputs:
        stage_supplied(args.outputs, files)
    for file in files:
        if not file.is_file() or file.stat().st_size == 0:
            raise ValueError(f"Missing source {file}")
    for file, dest in files.items():
        if args.write:
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(file, dest)
        elif (read(file) != read(dest) if file.suffix == ".json" else file.read_bytes() != dest.read_bytes()):
            raise ValueError(f"{dest} differs from {file}")
    if files:
        print(len(files), "files", "staged" if args.write else "matched")


if __name__ == "__main__":
    main()
