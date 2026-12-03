Licences of the third-party software in the Klarix updater image
================================================================

The list of every program and library with its version, licence and upstream address is /app/THIRD-PARTY-NOTICES.md, section
"Updater image". This folder holds the texts that belong to it.

  docker-cli-LICENSE.txt, docker-cli-NOTICE.txt             Docker CLI (Apache-2.0) and its NOTICE
  docker-compose-LICENSE.txt, docker-compose-NOTICE.txt     Docker Compose plugin (Apache-2.0) and its NOTICE
  go-modules-docker-cli.tsv / .txt                          the Go modules linked into the Docker CLI: module, version, licence;
  go-modules-docker-compose.tsv / .txt                      and the Compose plugin: the licence texts, each distinct text once
  microsoft-data-sqlite-LICENSE.txt                         Microsoft.Data.Sqlite, inside the updater program (MIT)
  sqlitepclraw-LICENSE.txt                                  SQLitePCLRaw, inside the updater program (Apache-2.0)
  sqlite-LICENSE.txt                                        SQLite, the native library /app/libe_sqlite3.so (public domain)
  musl-COPYRIGHT.txt                                        musl libc, the C library of this image (MIT, with the holders of the code)
  dotnet-runtime/                                           the .NET runtime inside the updater program: licence and third-party notices
  spdx/<id>.txt                                             the standard text of every licence the Alpine packages and the Go modules
                                                            use (GPL-2.0-or-later uses the text of GPL-2.0-only; the exception that goes
                                                            with libstdc++ and libgcc is GCC-exception-3.1)
  VERSIONS.txt                                              the versions these texts were collected for (checked against the programs
                                                            in the image by tests/update-e2e/scripts/entrypoint-test.sh)

Source code
-----------
The complete corresponding source code of every program and library in this image that is licensed under the GNU General Public
License, the GNU Lesser General Public License or the Mozilla Public License (BusyBox, apk-tools, util-linux setpriv, the GCC runtime
libraries, the GNU and other libraries of Alpine Linux, the certificate bundle, and the Go module github.com/hashicorp/go-version of the
Compose plugin) is published with every release: it is the file klarix-updater-<release tag>-sources.tar.gz on the GitHub release of the
same version, https://github.com/sushiflux/Klarix/releases. The release tag is "v" plus the version of this image (the label
org.opencontainers.image.version), with -nightly or -beta appended for a Nightly or Beta release. The index SOURCES.md in the archive lists
every package with its version, licence, origin and the SHA-256 sum of each file. How to find it is also described in
THIRD-PARTY-NOTICES.md, section "Source code of the container images".

Docker CLI, Compose, the other Go modules and the SQLite packages are used unmodified; their sources are at the addresses in
THIRD-PARTY-NOTICES.md (github.com/docker/cli, github.com/docker/compose, github.com/dotnet/dotnet, github.com/ericsink/SQLitePCL.raw,
sqlite.org, one repository per Go module as named in the .tsv files).

The source code of the Klarix updater itself is the repository https://github.com/sushiflux/Klarix (folder updater/).
