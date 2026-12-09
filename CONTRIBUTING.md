# Mitarbeiten an TirNaNog

1. **Verträge zuerst.** Ändert sich eine Schnittstelle, ein Datenformat oder eine Modulgrenze, wird
   zuerst der Vertrag in `docs/contracts/` angepasst und abgenommen.
2. **Prüfen wie die CI.** Vor jedem Commit `scripts/verify.sh` (bzw. `scripts/verify.ps1`). Das ist
   derselbe Befehl, den die CI ausführt.
3. **Commits** nach [Conventional Commits](https://www.conventionalcommits.org/de/) (`feat:`, `fix:`,
   `docs:` …), eine Sache pro Commit.
4. **CHANGELOG** im selben Commit unter `[Unveröffentlicht]` ergänzen.
5. **Entscheidungen** mit Tragweite als ADR in `docs/adr/`.
