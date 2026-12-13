#!/usr/bin/env python3
import sys
import os
import json
import hashlib
import argparse
from PIL import Image

def main():
    parser = argparse.ArgumentParser(description="Independent validate full assets audit")
    parser.add_argument("--root", default=os.path.dirname(os.path.abspath(__file__)), help="Root directory for assets")
    parser.add_argument("--manifest", default=None, help="Path to assets.json manifest")
    parser.add_argument("--output", default=None, help="Path to result.json output")
    args = parser.parse_args()

    root = args.root
    manifest_path = args.manifest or os.path.join(root,"assets.json")
    output_path = args.output or os.path.join(root,"result.json")

    errors = []
    checked = 0
    clips_checked = 0

    # 1. Read manifest once
    try:
        with open(manifest_path, "r", encoding="utf-8") as f:
            manifest_data = json.load(f)
    except Exception as e:
        errors.append(f"Failed to read manifest {manifest_path}: {e}")
        write_result(output_path, False, checked, 0, 0, clips_checked, errors)
        sys.exit(1)

    files_list = manifest_data.get("files", [])

    # 2. Independently construct exact required set under AetherSequenceGD/res/assets/sprites/cursed16/facing/
    body_keys = ["mage", "archer", "samurai", "slime", "minislime", "knight", "shade", "sentinel", "warden", "rotking", "golem"]
    echo_keys = ["slime", "minislime", "knight", "shade", "sentinel", "warden", "rotking", "golem"]

    body_count_expected = len(body_keys) * 48
    echo_count_expected = len(echo_keys) * 48
    total_expected = body_count_expected + echo_count_expected

    expected_paths = set()
    for bk in body_keys:
        for i in range(48):
            expected_paths.add(f"AetherSequenceGD/res/assets/sprites/cursed16/facing/{bk}_{i}.png")
    for ek in echo_keys:
        for i in range(48):
            expected_paths.add(f"AetherSequenceGD/res/assets/sprites/cursed16/facing/{ek}_{i}_echo.png")

    manifest_paths = [item.get("path") for item in files_list]
    manifest_paths_set = set(manifest_paths)

    # Reject missing, extra, duplicate, unexpected paths before file access
    if len(manifest_paths) != len(manifest_paths_set):
        errors.append("Manifest contains duplicate paths.")

    missing_paths = expected_paths - manifest_paths_set
    extra_paths = manifest_paths_set - expected_paths

    if missing_paths:
        errors.append(f"Missing expected paths in manifest: {sorted(list(missing_paths))[:5]} (total {len(missing_paths)})")
    if extra_paths:
        errors.append(f"Extra/unexpected paths in manifest: {sorted(list(extra_paths))[:5]} (total {len(extra_paths)})")

    if errors:
        write_result(output_path, False, checked, body_count_expected, echo_count_expected, clips_checked, errors)
        sys.exit(1)

    # Map manifest items by path for validation
    manifest_map = {item["path"]: item for item in files_list}

    bosses = {"warden", "rotking", "golem"}
    key_to_frames = {}

    # Initialize key_to_frames structure
    for bk in body_keys:
        key_to_frames[bk] = {}
    for ek in echo_keys:
        key_to_frames[ek + "_echo"] = {}

    # 3. Validate each file listed in manifest
    for path in sorted(expected_paths):
        item = manifest_map[path]
        full_path = os.path.join(root, path)

        # Check out-of-root reads / security
        try:
            rel = os.path.relpath(os.path.abspath(full_path), os.path.abspath(root))
            if rel.startswith("..") or os.path.isabs(rel):
                errors.append(f"Path escapes root: {path}")
                continue
        except Exception:
            errors.append(f"Invalid path traversal: {path}")
            continue

        if not os.path.exists(full_path):
            errors.append(f"File not found on disk: {path}")
            continue

        # Actual SHA256 check
        try:
            with open(full_path, "rb") as fp:
                file_bytes = fp.read()
                file_sha256 = hashlib.sha256(file_bytes).hexdigest()
        except Exception as e:
            errors.append(f"Failed to read file {path}: {e}")
            continue

        if file_sha256 != item.get("sha256"):
            errors.append(f"SHA256 mismatch for {path}: expected {item.get('sha256')}, got {file_sha256}")

        # Image checks using Pillow
        try:
            with Image.open(full_path) as img:
                img_mode = img.mode
                img_size = img.size

                if img_mode != "RGBA":
                    errors.append(f"Image {path} mode is {img_mode}, require RGBA")

                # Parse prefix and index
                name = os.path.basename(path)
                stem=name.removesuffix(".png")
                is_echo=stem.endswith("_echo")
                stem=stem.removesuffix("_echo")
                prefix,index_text=stem.rsplit("_",1)
                idx=int(index_text)
                key_name=prefix+("_echo" if is_echo else "")

                expected_dim = (192, 192) if prefix in bosses else (96, 96)
                if img_size != expected_dim:
                    errors.append(f"Dimension mismatch for {path}: got {img_size}, expected {expected_dim}")

                manifest_size = item.get("size")
                if manifest_size and list(img_size) != manifest_size:
                    errors.append(f"Manifest size mismatch for {path}: manifest {manifest_size}, actual {list(img_size)}")

                w, h = img_size
                # Require nonempty alpha
                alpha = img.getchannel("A")
                extrema = alpha.getextrema()
                if extrema[1] == 0:
                    errors.append(f"Image {path} has empty alpha channel (all transparent)")

                # Fully transparent corners
                corners = [(0, 0), (0, h - 1), (w - 1, 0), (w - 1, h - 1)]
                for cx, cy in corners:
                    pixel = img.getpixel((cx, cy))
                    if pixel[3] != 0:
                        errors.append(f"Image {path} corner ({cx},{cy}) is not fully transparent: alpha={pixel[3]}")

                # Store for clip checking
                key_to_frames[key_name][idx] = full_path

        except Exception as e:
            errors.append(f"Failed to parse image {path}: {e}")
            continue

        checked += 1

    if errors:
        write_result(output_path, False, checked, body_count_expected, echo_count_expected, clips_checked, errors)
        sys.exit(1)

    # 4. Check EVERY sequential four-frame clip for >= 2 distinct decoded RGBA pixel hashes, separately each key AND body/echo
    total_keys = len(body_keys) + len(echo_keys) # 11 body + 8 echo = 19 keys
    for key, frames_dict in key_to_frames.items():
        if len(frames_dict) != 48:
            errors.append(f"Key {key} does not have exactly 48 frames (has {len(frames_dict)})")
            continue

        for start in range(0, 48, 4):
            clip_paths = [frames_dict[i] for i in range(start, start + 4)]
            pixel_hashes = set()
            for p in clip_paths:
                try:
                    with Image.open(p) as img:
                        rgba_img = img.convert("RGBA")
                        px_bytes = rgba_img.tobytes()
                        ph = hashlib.sha256(px_bytes).hexdigest()
                        pixel_hashes.add(ph)
                except Exception as e:
                    errors.append(f"Failed to process frame {p} in clip: {e}")

            if len(pixel_hashes) < 2:
                errors.append(f"Clip for key '{key}' frames {start}..{start+3} has only {len(pixel_hashes)} distinct decoded RGBA pixel hash(es) (requires >=2)")
            clips_checked += 1

    passed = len(errors) == 0
    write_result(output_path, passed, checked, body_count_expected, echo_count_expected, clips_checked, errors)

    if not passed:
        sys.exit(1)
    else:
        sys.exit(0)

def write_result(output_path, passed, checked, body_count, echo_count, clips_checked, errors):
    data = {
        "passed": passed,
        "checked": checked,
        "body_count": body_count,
        "echo_count": echo_count,
        "clips_checked": clips_checked,
        "errors": errors
    }
    with open(output_path, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=2)

if __name__ == "__main__":
    main()
