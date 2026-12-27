"""Offline demo package (RAD NFR-K2): a backup of the dev database and a zip of the raw dataset.

The package is delivered with the thesis, not committed (the dataset has no license file, and the backup holds
user accounts). Both commands talk to the docker compose SQL Server container and read MSSQL_SA_PASSWORD from .env.

Usage (from the repository root):
  python tools/demo_package.py pack [out_dir]          write out_dir/HoopTacToe.bak and out_dir/hooptactoe-dataset.zip
                                                       (default: dist/demo-package)
  python tools/demo_package.py restore <HoopTacToe.bak>  replace the HoopTacToe database with the backup

Stop the web app before restoring: open connections are closed and the database is replaced.
"""

import os
import subprocess
import sys
import zipfile
from pathlib import Path

DATABASE = "HoopTacToe"
CONTAINER_BACKUP = "/var/opt/mssql/backup/HoopTacToe.bak"
SQLCMD = "/opt/mssql-tools18/bin/sqlcmd"


def sa_password() -> str:
    for line in Path(".env").read_text(encoding="utf-8").splitlines():
        key, _, value = line.partition("=")
        if key.strip() == "MSSQL_SA_PASSWORD":
            return value.strip()
    raise SystemExit("MSSQL_SA_PASSWORD is not set in .env (see .env.example).")


def container() -> str:
    found = subprocess.run(["docker", "compose", "ps", "-q", "sqlserver"], capture_output=True, text=True, check=True).stdout.strip()
    if not found:
        raise SystemExit("The sqlserver container is not running: docker compose up -d sqlserver")
    return found


def sql(container_id: str, query: str) -> None:
    # -I: quoted identifiers on (filtered indexes need it); -b: fail on SQL errors. The password goes in the environment.
    # Not check=True: a CalledProcessError would print the command line, password included.
    result = subprocess.run(
        ["docker", "exec", "-e", f"SQLCMDPASSWORD={sa_password()}", container_id,
         SQLCMD, "-S", "localhost", "-U", "sa", "-C", "-I", "-b", "-Q", query])
    if result.returncode != 0:
        raise SystemExit(f"sqlcmd failed (exit code {result.returncode}); see the SQL Server message above.")


def backup_folder(container_id: str) -> None:
    # A file copied in by `docker cp` belongs to root, and SQL Server (user mssql) cannot overwrite it.
    subprocess.run(["docker", "exec", "-u", "root", container_id, "mkdir", "-p", "/var/opt/mssql/backup"], check=True)
    subprocess.run(["docker", "exec", "-u", "root", container_id, "chown", "-R", "mssql:mssql", "/var/opt/mssql/backup"], check=True)


def pack(out_dir: Path) -> None:
    raw = Path("data/raw")
    if not any(raw.glob("*.csv")):
        raise SystemExit("data/raw is empty: python tools/download_dataset.py")

    out_dir.mkdir(parents=True, exist_ok=True)
    container_id = container()
    backup_folder(container_id)
    sql(container_id, f"BACKUP DATABASE [{DATABASE}] TO DISK = N'{CONTAINER_BACKUP}' WITH INIT, COPY_ONLY, COMPRESSION")
    subprocess.run(["docker", "cp", f"{container_id}:{CONTAINER_BACKUP}", str(out_dir / "HoopTacToe.bak")], check=True)

    with zipfile.ZipFile(out_dir / "hooptactoe-dataset.zip", "w", zipfile.ZIP_DEFLATED) as archive:
        for file in sorted(raw.glob("*.csv")):
            archive.write(file, f"data/raw/{file.name}")

    for file in sorted(out_dir.iterdir()):
        print(f"{file}  {file.stat().st_size / 1_000_000:.1f} MB")


def restore(backup: Path) -> None:
    if not backup.is_file():
        raise SystemExit(f"No backup at {backup}")

    container_id = container()
    backup_folder(container_id)
    subprocess.run(["docker", "cp", str(backup), f"{container_id}:{CONTAINER_BACKUP}"], check=True)
    backup_folder(container_id)
    sql(container_id,
        f"IF DB_ID(N'{DATABASE}') IS NOT NULL ALTER DATABASE [{DATABASE}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; "
        f"RESTORE DATABASE [{DATABASE}] FROM DISK = N'{CONTAINER_BACKUP}' WITH REPLACE; "
        f"ALTER DATABASE [{DATABASE}] SET MULTI_USER;")
    print(f"Restored {DATABASE} from {backup}")


def main() -> int:
    # Paths given on the command line are relative to where the script was started; the rest to the repository root.
    args = [str(Path(a).resolve()) if i > 0 else a for i, a in enumerate(sys.argv[1:])]
    os.chdir(Path(__file__).resolve().parent.parent)
    match args:
        case ["pack"]:
            pack(Path("dist/demo-package"))
        case ["pack", out_dir]:
            pack(Path(out_dir))
        case ["restore", backup]:
            restore(Path(backup))
        case _:
            print(__doc__)
            return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
