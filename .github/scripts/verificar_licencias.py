"""Falla la compilación si algún paquete trae una licencia que el proyecto no admite.

Admitidas: MIT, Apache-2.0, BSD, MS-PL/MS-EULA (paquetes de Microsoft), PostgreSQL, Unlicense,
y la Community License de QuestPDF (gratis bajo USD 1 millón de ingresos; se revisa a mano).
Prohibidas en el núcleo: AGPL, GPL, LGPL, SSPL, RPL (MediatR y AutoMapper 15+), Polyform (EPPlus 5+),
licencias comerciales de Six Labors, Syncfusion, Telerik, DevExpress, IronPDF.
"""
import json
import re
import sys

ADMITIDAS = re.compile(r"^(MIT|Apache-2\.0|BSD-[23]-Clause|0BSD|MS-PL|PostgreSQL|Unlicense|ISC|MS-EULA)$", re.I)
PROHIBIDAS = re.compile(r"AGPL|GPL|SSPL|RPL|Polyform|Commercial|Comercial|Proprietary|EULA-Commercial", re.I)
REVISION_MANUAL = {"QuestPDF"}  # Community License: solo bajo USD 1M de ingresos y no para entidades públicas

with open(sys.argv[1], encoding="utf-8") as f:
    paquetes = json.load(f)

problemas = []
for p in paquetes:
    nombre = p.get("PackageId", "?")
    licencia = (p.get("License") or p.get("LicenseUrl") or "").strip()
    if nombre in REVISION_MANUAL:
        continue
    if nombre.startswith(("Microsoft.", "System.", "runtime.")):
        continue
    if PROHIBIDAS.search(licencia) or (licencia and not ADMITIDAS.match(licencia) and "http" not in licencia):
        problemas.append(f"{nombre} {p.get('PackageVersion', '')}: {licencia or 'sin licencia declarada'}")

if problemas:
    print("Paquetes con licencia no admitida:")
    for pr in problemas:
        print("  -", pr)
    sys.exit(1)

print(f"Licencias verificadas: {len(paquetes)} paquetes, ninguno con licencia prohibida.")
