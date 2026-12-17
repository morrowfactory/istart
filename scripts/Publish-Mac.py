"""Publish a verified main-branch macOS preview from release-macos.yml."""
import hashlib
import json
import os
import plistlib
import re
import subprocess
import tempfile
from datetime import datetime, timedelta, timezone
from pathlib import Path


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def output(*args):
    return subprocess.check_output(args, text=True).strip()


def api(route):
    return json.loads(output("gh", "api", f"repos/{repo}/{route}"))


def latest():
    require(api("commits/main")["sha"] == sha, "主线发生变化，停止发布")


def release(*args):
    subprocess.run(["gh", "release", *args, "--repo", repo], check=True)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


repo = os.environ["GITHUB_REPOSITORY"]
sha = os.environ["RELEASE_SHA"]
build = os.environ["BUILD_RUN_ID"]
approval = os.environ["RELEASE_APPROVAL"].strip()
require(repo == "morrowfactory/istart" and approval and sha == output("git", "rev-parse", "HEAD"),
        "仓库、授权或检出提交不符")
latest()
info = plistlib.loads(Path("src/IStart.Mac/Info.plist").read_bytes())
version = f'{info["CFBundleShortVersionString"]}-preview.{info["CFBundleVersion"]}'
require(re.fullmatch(r"\d+\.\d+\.\d+-preview\.\d+", version), "仅允许 Mac 预览版")
tag = "mac-v" + version
name = f"iStart-Mac-{version}-universal.dmg"
root = Path("release-artifacts")
package = root / name
checksum = root / (name + ".sha256")
source = root / "source-commit.txt"
require(set(root.iterdir()) == {package, checksum, source} and
        all(f.is_file() and not f.is_symlink() for f in root.iterdir()), "Mac 构建产物清单不符")
require(source.read_text().strip() == sha and package.stat().st_size > 512, "映像来源或大小错误")
hash_value = digest(package)
require(checksum.read_text().split() == [hash_value, name], "映像校验失败")
require(not any(r["ref"] == f"refs/tags/{tag}" for r in api(f"git/matching-refs/tags/{tag}"))
        and tag not in output("gh", "api", "--paginate", f"repos/{repo}/releases?per_page=100",
                              "--jq", ".[].tag_name").splitlines(), "Mac 标签或发布记录已存在，禁止覆盖")

# The reporting number follows the Beijing commit date and main's first-parent order.
zone = timezone(timedelta(hours=8))
dates = [datetime.fromtimestamp(int(t), zone).date() for t in
         output("git", "log", "--first-parent", "--format=%ct", sha).splitlines()]
report = f"V{dates[0]:%y%m%d}.{dates.count(dates[0])}"
title = f"Mac {report}（{sha[:7]}） · iStart for Mac {version} 预览版"
url = f"https://github.com/{repo}/actions/runs/{build}"
manifest = root / "mac-release-manifest.json"
manifest.write_text(json.dumps({
    "platform": "macOS", "version": version, "tag": tag, "report_version": report,
    "release_sha": sha, "build_run_id": build, "build_run_url": url,
    "installer": name, "installer_bytes": package.stat().st_size, "installer_sha256": hash_value,
    "approval_note": approval, "main_protected": api("branches/main")["protected"]
}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

with tempfile.TemporaryDirectory() as temp:
    notes = Path(temp) / "notes.md"
    notes.write_text(f"""## {title}

[下载 Mac 通用安装包](https://github.com/{repo}/releases/download/{tag}/{name}) · [中文使用说明](https://github.com/{repo}/blob/{sha}/docs/zh-CN/MACOS.md)

适用于 macOS {info['LSMinimumSystemVersion']} 及以上，Apple 芯片和 Intel 共用一份 DMG。此版本独立编号，不参与 Windows 自动更新。

- 在菜单栏或通过 ⌥ 空格打开，支持搜索、拖放、图标和列表、中英文及两种导航布局。
- 集中访问软件、最近文件、文件夹、网站和「我的 Mac」。聚焦与浏览器历史默认关闭。
- 打开 DMG，将 iStart 拖入「应用程序」后启动。使用临时签名，尚未通过 Apple 公证，首次启动可能出现安全提示。
- 截屏使用 macOS 系统工具。此预览版需手动更新。登录启动、系统权限和多屏使用仍需用户环境验证。

来源提交为 {sha}。 [双架构构建和验证]({url})已通过。

SHA-256 为 `{hash_value}`。

{approval}
""", encoding="utf-8")
    files = [package, checksum, manifest]
    latest()
    release("create", tag, "--target", sha, "--title", title, "--notes-file", notes,
            "--prerelease", "--draft")
    release("upload", tag, *files)
    latest()
    release("edit", tag, "--draft=false", "--latest=false")
    published = api(f"releases/tags/{tag}")
    require(not published["draft"] and published["prerelease"] and api(f"commits/{tag}")["sha"] == sha,
            "Mac 公开状态或标签不符")
    require(sorted(a["name"] for a in published["assets"]) == sorted(f.name for f in files),
            "公开附件清单不符")
    release("download", tag, "--dir", temp)
    require(all(digest(Path(temp) / f.name) == digest(f) for f in files), "公开附件回读校验失败")
    latest()
    print(title, published["html_url"], hash_value)
