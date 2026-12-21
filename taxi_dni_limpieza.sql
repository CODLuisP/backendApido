-- Limpieza de DNI en taxi, a partir de los reportes 4a-4d de taxi_modulos.sql.
-- Ejecutar por bloques y mirar cada VISTA PREVIA antes del UPDATE que sigue.

-- 0) Respaldo de los DNI actuales (con llave primaria: DigitalOcean la exige)
CREATE TABLE taxi_respaldo_dni (PRIMARY KEY (codtaxi)) AS SELECT codtaxi, dni FROM taxi;

SET SQL_SAFE_UPDATES = 0;

-- ============ A) Correcciones seguras ============
-- A1) Textos que no son un DNI: la palabra "null", vacíos, "-", "0" y el DNI de relleno 12345678
SELECT codtaxi, codusuario, apellidos, dni FROM taxi
WHERE dni IS NOT NULL AND (LOWER(TRIM(dni)) IN ('null', '', '-', '0') OR TRIM(dni) = '12345678');   -- vista previa

UPDATE taxi SET dni = NULL
WHERE dni IS NOT NULL AND (LOWER(TRIM(dni)) IN ('null', '', '-', '0') OR TRIM(dni) = '12345678');

-- A2) DNI de 8 dígitos con signos alrededor (p. ej. ':45031710')
SELECT codtaxi, codusuario, apellidos, dni FROM taxi WHERE dni REGEXP '^[: .-]+[0-9]{8}[: .-]*$|^[0-9]{8}[: .-]+$';   -- vista previa

UPDATE taxi SET dni = REGEXP_REPLACE(dni, '[^0-9]', '')
WHERE dni REGEXP '^[: .-]+[0-9]{8}[: .-]*$|^[0-9]{8}[: .-]+$';

-- ============ B) Documentos con ceros perdidos o de más (OPCIONAL: decidir antes) ============
-- Cédulas y carnés que vienen con 6-7 dígitos o con ceros de más ('3313426', '003313426', '005416592'):
-- se les quitan los ceros del inicio y se completa a 8 con ceros a la izquierda ('03313426', '05416592').
-- Un mismo documento escrito de dos formas queda igual y aparecerá en el reporte de repetidos.
SELECT codtaxi, codusuario, apellidos, dni,
       LPAD(TRIM(LEADING '0' FROM dni), 8, '0') AS dni_nuevo
FROM taxi
WHERE dni REGEXP '^[0-9]{6,10}$' AND dni NOT REGEXP '^[0-9]{8}$'
  AND LENGTH(TRIM(LEADING '0' FROM dni)) BETWEEN 6 AND 8;   -- vista previa

-- UPDATE taxi SET dni = LPAD(TRIM(LEADING '0' FROM dni), 8, '0')
-- WHERE dni REGEXP '^[0-9]{6,10}$' AND dni NOT REGEXP '^[0-9]{8}$'
--   AND LENGTH(TRIM(LEADING '0' FROM dni)) BETWEEN 6 AND 8;

-- ============ C) Cargar modulos a los que ahora tienen DNI válido ============
UPDATE taxi
SET modulos = CONCAT('[', CASE
        WHEN ruta = '1' OR turismo = '1'
            THEN CONCAT_WS(',', IF(turismo = '1', '"turismo"', NULL), IF(ruta = '1', '"rutas"', NULL))
        ELSE '"conductor"'
    END, ']')
WHERE modulos IS NULL AND (estado = 'A' OR turismo = '1')
  AND dni REGEXP '^[0-9]{8}$';

SET SQL_SAFE_UPDATES = 1;

-- ============ D) Para la campaña con los clientes ============
-- Repetidos con detalle: quién es, de qué empresa, estado y usuario. Con la regla "un conductor, una empresa"
-- el cliente debe dejar activa una sola ficha por DNI.
SELECT t.dni, t.codusuario AS empresa, t.codtaxi, t.login, t.apellidos, t.nombres, t.estado, t.turismo, t.ruta
FROM taxi t
JOIN (SELECT dni FROM taxi WHERE (estado = 'A' OR turismo = '1') AND dni IS NOT NULL
      GROUP BY dni HAVING COUNT(*) > 1) d ON d.dni = t.dni
WHERE t.estado = 'A' OR t.turismo = '1'
ORDER BY t.dni, t.codusuario;
