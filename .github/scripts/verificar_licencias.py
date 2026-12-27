"""Verifica la licencia de todos los paquetes NuGet de la solución (directos y transitivos).

Lee `dotnet list package --include-transitive --format json`, descarga el .nuspec de cada paquete
desde nuget.org y falla si alguna licencia no está admitida.

Admitidas: MIT, Apache-2.0, BSD, 0BSD, ISC, MS-PL, Unlicense, PostgreSQL y los paquetes de Microsoft
(licencia MIT o la de .NET).  Revisión manual: QuestPDF (Community License, gratis bajo USD 1 millón
de ingresos y no para entidades públicas).  Prohibidas en el núcleo: AGPL, GPL, LGPL, SSPL, RPL
(MediatR y AutoMapper 15+), Polyform (EPPlus 5+), y las comerciales de Six Labors, Syncfusion,
Telerik, DevExpress e IronPDF.

Uso:  python3 verificar_licencias.py AcueductoComunitario.sln [salida.json]
"""
import json
import re
import subprocess
import sys
import urllib.request
import xml.etree.ElementTree as ET

ADMITIDAS = re.compile(r"^(MIT|Apache-2\.0|BSD-[23]-Clause|0BSD|ISC|MS-PL|PostgreSQL|Unlicense)$", re.I)
PROHIBIDAS = re.compile(r"AGPL|GPL|SSPL|RPL|Polyform|Commercial|Proprietary", re.I)
URLS_ADMITIDAS = ("https://licenses.nuget.org/MIT", "https://licenses.nuget.org/Apache-2.0",
                  "https://go.microsoft.com/fwlink/?LinkId=329770", "https://github.com/dotnet/",
                  "https://raw.githubusercontent.com/xunit/xunit/master/license.txt")
REVISION_MANUAL = {"questpdf"}
NS = {"n": ""}


def paquetes(sln):
    salida = subprocess.run(
        ["dotnet", "list", sln, "package", "--include-transitive", "--format", "json"],
        capture_output=True, text=True, check=True).stdout
    datos = json.loads(salida)
    vistos = {}
    for proyecto in datos.get("projects", []):
        for marco in proyecto.get("frameworks", []):
            for clave in ("topLevelPackages", "transitivePackages"):
                for p in marco.get(clave, []):
                    version = p.get("resolvedVersion") or p.get("requestedVersion")
                    vistos[(p["id"].lower(), version)] = p["id"]
    return vistos


def licencia_de(pid, version):
    url = f"https://api.nuget.org/v3-flatcontainer/{pid}/{version.lower()}/{pid}.nuspec"
    with urllib.request.urlopen(url, timeout=30) as r:
        raiz = ET.fromstring(r.read())
    ns = raiz.tag.split("}")[0] + "}" if raiz.tag.startswith("{") else ""
    meta = raiz.find(f"{ns}metadata")
    lic = meta.find(f"{ns}license") if meta is not None else None
    if lic is not None and lic.text:
        return lic.get("type", "expression"), lic.text.strip()
    lu = meta.find(f"{ns}licenseUrl") if meta is not None else None
    return "url", (lu.text.strip() if lu is not None and lu.text else "")


def main():
    sln = sys.argv[1]
    salida = sys.argv[2] if len(sys.argv) > 2 else None
    lista = paquetes(sln)
    informe, problemas, manual = [], [], []
    for (pid, version), nombre in sorted(lista.items()):
        try:
            tipo, valor = licencia_de(pid, version)
        except Exception as ex:  # noqa: BLE001
            tipo, valor = "error", str(ex)
        informe.append({"paquete": nombre, "version": version, "tipo": tipo, "licencia": valor})

        if pid in REVISION_MANUAL:
            manual.append(f"{nombre} {version}: {valor}")
            continue
        if pid.startswith(("microsoft.", "system.", "runtime.")) and tipo in ("expression", "url"):
            continue
        if tipo == "expression" and ADMITIDAS.match(valor) and not PROHIBIDAS.search(valor):
            continue
        if tipo == "url" and valor.startswith(URLS_ADMITIDAS):
            continue
        if tipo == "file":
            # Licencia embebida en el paquete: se revisa a mano la primera vez.
            manual.append(f"{nombre} {version}: archivo {valor} dentro del paquete")
            continue
        problemas.append(f"{nombre} {version}: {valor or 'sin licencia declarada'} ({tipo})")

    if salida:
        with open(salida, "w", encoding="utf-8") as f:
            json.dump(informe, f, ensure_ascii=False, indent=2)

    print(f"{len(informe)} paquetes revisados.")
    if manual:
        print("Revisión manual:")
        for m in manual:
            print("  -", m)
    if problemas:
        print("Paquetes con licencia no admitida:")
        for p in problemas:
            print("  -", p)
        sys.exit(1)
    print("Ninguna licencia prohibida.")


if __name__ == "__main__":
    main()
