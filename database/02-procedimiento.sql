CREATE OR REPLACE PROCEDURE INV_REGISTRAR_MOVIMIENTO (
    p_operacion_id IN VARCHAR2,
    p_codigo IN VARCHAR2,
    p_tipo IN VARCHAR2,
    p_cantidad IN NUMBER,
    p_saldo OUT NUMBER,
    p_fecha_utc OUT TIMESTAMP,
    p_repetida OUT NUMBER
) AUTHID DEFINER IS
    v_codigo VARCHAR2(32767) := UPPER(TRIM(p_codigo));
    v_stock INV_PRODUCTOS.STOCK%TYPE;

    FUNCTION responder_repeticion RETURN BOOLEAN IS
        v_anterior INV_MOVIMIENTOS%ROWTYPE;
    BEGIN
        SELECT * INTO v_anterior
        FROM INV_MOVIMIENTOS
        WHERE OPERACION_ID = p_operacion_id;

        IF v_anterior.CODIGO <> v_codigo OR v_anterior.TIPO <> p_tipo OR
            v_anterior.CANTIDAD <> p_cantidad THEN
            RAISE_APPLICATION_ERROR(-20004, 'El identificador ya pertenece a otro movimiento.');
        END IF;

        p_saldo := v_anterior.SALDO;
        p_fecha_utc := v_anterior.FECHA_UTC;
        p_repetida := 1;
        RETURN TRUE;
    EXCEPTION
        WHEN NO_DATA_FOUND THEN RETURN FALSE;
    END responder_repeticion;
BEGIN
    IF p_operacion_id IS NULL OR p_operacion_id = '00000000-0000-0000-0000-000000000000'
        OR LENGTH(p_operacion_id) <> 36 OR NOT REGEXP_LIKE(
        p_operacion_id,
        '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
        'c'
    ) OR v_codigo IS NULL OR NOT REGEXP_LIKE(v_codigo, '^[A-Z0-9][A-Z0-9._-]{0,31}$', 'c') OR
        p_tipo IS NULL OR p_tipo NOT IN ('entrada', 'salida') OR
        p_cantidad IS NULL OR p_cantidad < 1 OR p_cantidad > 1000000000 OR p_cantidad <> TRUNC(p_cantidad)
    THEN
        RAISE_APPLICATION_ERROR(-20001, 'Los datos del movimiento son invalidos.');
    END IF;

    IF responder_repeticion THEN
        RETURN;
    END IF;

    BEGIN
        SELECT STOCK INTO v_stock
        FROM INV_PRODUCTOS
        WHERE CODIGO = v_codigo
        FOR UPDATE;
    EXCEPTION
        WHEN NO_DATA_FOUND THEN
            RAISE_APPLICATION_ERROR(-20002, 'No existe el producto indicado.');
    END;

    -- Otra sesion pudo confirmar la misma operacion mientras esperabamos el bloqueo.
    IF responder_repeticion THEN
        RETURN;
    END IF;

    SELECT STOCK INTO v_stock FROM INV_PRODUCTOS WHERE CODIGO = v_codigo;
    p_saldo := CASE WHEN p_tipo = 'entrada' THEN v_stock + p_cantidad ELSE v_stock - p_cantidad END;

    IF p_saldo < 0 THEN
        RAISE_APPLICATION_ERROR(-20003, 'El stock disponible es insuficiente.');
    END IF;

    IF p_saldo > 1000000000 THEN
        RAISE_APPLICATION_ERROR(-20005, 'El saldo supera el maximo permitido.');
    END IF;

    p_fecha_utc := SYS_EXTRACT_UTC(SYSTIMESTAMP);
    p_repetida := 0;
    BEGIN
        INSERT INTO INV_MOVIMIENTOS (OPERACION_ID, CODIGO, TIPO, CANTIDAD, SALDO, FECHA_UTC)
        VALUES (p_operacion_id, v_codigo, p_tipo, p_cantidad, p_saldo, p_fecha_utc);
    EXCEPTION
        WHEN DUP_VAL_ON_INDEX THEN
            -- El mismo identificador tambien puede competir desde otro producto.
            IF responder_repeticion THEN
                RETURN;
            END IF;
            RAISE;
    END;

    UPDATE INV_PRODUCTOS SET STOCK = p_saldo WHERE CODIGO = v_codigo;
END INV_REGISTRAR_MOVIMIENTO;
/

DECLARE
    v_errores NUMBER;
BEGIN
    SELECT COUNT(*) INTO v_errores
    FROM ALL_ERRORS
    WHERE OWNER = SYS_CONTEXT('USERENV', 'CURRENT_SCHEMA')
      AND NAME = 'INV_REGISTRAR_MOVIMIENTO'
      AND TYPE = 'PROCEDURE'
      AND ATTRIBUTE = 'ERROR';

    IF v_errores > 0 THEN
        RAISE_APPLICATION_ERROR(-20006, 'Revisar errores de compilacion de INV_REGISTRAR_MOVIMIENTO.');
    END IF;
END;
/
