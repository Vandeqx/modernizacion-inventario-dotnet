"""Prueba de continuidad para una base Oracle de demostración recién creada."""

import argparse
import json
import subprocess
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from time import monotonic, sleep
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen
from uuid import uuid4


RAIZ = Path(__file__).resolve().parent.parent
PRODUCTO = "BOD-101"


def http(base, ruta, datos=None):
    cuerpo = json.dumps(datos).encode() if datos is not None else None
    peticion = Request(base + ruta, data=cuerpo, headers={"Content-Type": "application/json"})
    try:
        with urlopen(peticion, timeout=15) as respuesta:
            return respuesta.status, json.load(respuesta)
    except HTTPError as error:
        with error:
            return error.code, error.read().decode("utf-8", errors="replace")


def esperar_api(base):
    limite = monotonic() + 90
    while monotonic() < limite:
        try:
            with urlopen(base + "/health/ready", timeout=5) as respuesta:
                if respuesta.status == 200:
                    return
        except URLError:
            sleep(2)
    raise RuntimeError("La API no confirmó la conexión con Oracle a tiempo.")


def estado(base, codigo, stock):
    status, producto = http(base, f"/api/productos/{codigo}")
    assert status == 200 and producto["stock"] == stock, (status, producto, stock)


def movimiento(clave, tipo, cantidad, codigo=PRODUCTO):
    return {"operacionId": str(clave), "codigo": codigo, "tipo": tipo, "cantidad": cantidad}


def legado(datos, saldo=None, repetida=0, error=None):
    clave, codigo, tipo, cantidad = (datos[campo] for campo in ("operacionId", "codigo", "tipo", "cantidad"))
    comprobar = (
        f"IF v_saldo <> {saldo} OR v_repetida <> {repetida} THEN "
        "  RAISE_APPLICATION_ERROR(-20991, 'Respuesta inesperada del legado'); "
        "END IF;"
        if error is None else "RAISE_APPLICATION_ERROR(-20992, 'El legado aceptó una operación inválida');"
    )
    capturar = (
        "EXCEPTION WHEN OTHERS THEN IF SQLCODE <> "
        f"{error} THEN RAISE; END IF; ROLLBACK;"
        if error is not None else ""
    )
    sql = f"""
WHENEVER OSERROR EXIT FAILURE ROLLBACK
WHENEVER SQLERROR EXIT FAILURE ROLLBACK
SET FEEDBACK OFF
DECLARE
    v_saldo NUMBER;
    v_fecha TIMESTAMP;
    v_repetida NUMBER;
BEGIN
    INV_REGISTRAR_MOVIMIENTO('{clave}', '{codigo}', '{tipo}', {cantidad},
                            v_saldo, v_fecha, v_repetida);
    {comprobar}
    COMMIT;
    {capturar}
END;
/
EXIT SUCCESS
"""
    comando = r'sqlplus -L -S "$APP_USER/\"$APP_USER_PASSWORD\"@//127.0.0.1:1521/FREEPDB1"'
    resultado = subprocess.run(
        ["docker", "compose", "exec", "-T", "oracle", "bash", "-c", comando],
        cwd=RAIZ, input=sql, text=True, encoding="utf-8", capture_output=True, timeout=45,
    )
    assert resultado.returncode == 0, resultado.stdout + resultado.stderr


def probar(base):
    esperar_api(base)
    assert http(base, "/swagger/v1/swagger.json")[0] == 200
    estado(base, PRODUCTO, 4)
    estado(base, "BOD-205", 28)

    retiro_invalido = movimiento(uuid4(), "salida", 6)
    legado(retiro_invalido, error=-20003)
    assert http(base, "/api/movimientos", retiro_invalido)[0] == 409
    estado(base, PRODUCTO, 4)

    entrada_legacy = movimiento(uuid4(), "entrada", 10)
    legado(entrada_legacy, saldo=14)
    estado(base, PRODUCTO, 14)
    repeticion = http(base, "/api/movimientos", entrada_legacy)
    assert repeticion[0] == 200 and repeticion[1]["saldo"] == 14, repeticion

    salida = movimiento(uuid4(), "salida", 6)
    resultado = http(base, "/api/movimientos", salida)
    assert resultado[0] == 201 and resultado[1]["saldo"] == 8, resultado
    assert http(base, "/api/movimientos", salida) == (200, resultado[1])
    assert http(base, "/api/movimientos", salida | {"cantidad": 5})[0] == 409
    legado(salida, saldo=8, repetida=1)
    estado(base, PRODUCTO, 8)
    print("Legado y API leen y escriben sobre el mismo saldo e historial.")

    with ThreadPoolExecutor(max_workers=2) as ejecutor:
        def guardar(datos):
            return http(base, "/api/movimientos", datos)

        solicitudes = [movimiento(uuid4(), "salida", 6) for _ in range(2)]
        respuestas = list(ejecutor.map(guardar, solicitudes))
        assert sorted(status for status, _ in respuestas) == [201, 409], respuestas
        estado(base, PRODUCTO, 2)

        clave_compartida = uuid4()
        solicitudes = [movimiento(clave_compartida, "entrada", 1, codigo)
                       for codigo in (PRODUCTO, "BOD-205")]
        respuestas = list(ejecutor.map(guardar, solicitudes))
        assert sorted(status for status, _ in respuestas) == [201, 409], respuestas
        ganador = next(respuesta["codigo"] for status, respuesta in respuestas if status == 201)
        estado(base, PRODUCTO, 2 + (ganador == PRODUCTO))
        estado(base, "BOD-205", 28 + (ganador == "BOD-205"))

    status, historial = http(base, f"/api/productos/{PRODUCTO}/movimientos")
    assert status == 200
    claves = [registro["operacionId"] for registro in historial]
    assert entrada_legacy["operacionId"] in claves and claves.count(salida["operacionId"]) == 1
    print("Verificadas concurrencia, repetición de movimientos y conservación de datos en Oracle.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--api", default="http://127.0.0.1:5180")
    probar(parser.parse_args().api.rstrip("/"))
