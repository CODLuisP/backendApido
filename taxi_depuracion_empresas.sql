-- Depuración de conductores de empresas que ya no trabajan con Velsat.
-- Se conservan solo las empresas: movilbus, cgacela, mitsubishi (usuarios de transmisión) y talma.
-- Todo lo demás en taxi se borra. Ejecutar por bloques, mirando cada VISTA PREVIA antes del DELETE.
-- Hacerlo ANTES de taxi_dni_limpieza.sql.

-- 1) VISTA PREVIA: todas las empresas que hay en taxi, con cuántas fichas tienen y cuántas están activas.
--    Revisa que no aparezca aquí una empresa que sí trabaje con nosotros y no esté en la lista a conservar.
SELECT COALESCE(LOWER(TRIM(codusuario)), '(sin empresa)') AS empresa,
       COUNT(*) AS fichas,
       SUM(estado = 'A' OR turismo = '1') AS activas,
       CASE WHEN LOWER(TRIM(codusuario)) IN ('movilbus', 'cgacela', 'mitsubishi', 'talma') THEN 'CONSERVAR' ELSE 'BORRAR' END AS accion
FROM taxi
GROUP BY COALESCE(LOWER(TRIM(codusuario)), '(sin empresa)'), accion
ORDER BY accion, fichas DESC;

-- 2) Tablas que apuntan a taxi con llave foránea (si hay, el DELETE falla o borra en cascada: revisar).
SELECT TABLE_NAME, COLUMN_NAME, CONSTRAINT_NAME
FROM information_schema.KEY_COLUMN_USAGE
WHERE REFERENCED_TABLE_SCHEMA = DATABASE() AND REFERENCED_TABLE_NAME = 'taxi';

-- 3) Respaldo COMPLETO de las fichas que se van a borrar (con llave primaria: DigitalOcean la exige).
--    Si algo sale mal, de aquí se recuperan.
CREATE TABLE taxi_respaldo_depuracion (PRIMARY KEY (codtaxi)) AS
SELECT * FROM taxi
WHERE COALESCE(LOWER(TRIM(codusuario)), '') NOT IN ('movilbus', 'cgacela', 'mitsubishi', 'talma');

SELECT COUNT(*) AS fichas_a_borrar FROM taxi_respaldo_depuracion;
SELECT COUNT(*) AS fichas_que_se_quedan FROM taxi
WHERE COALESCE(LOWER(TRIM(codusuario)), '') IN ('movilbus', 'cgacela', 'mitsubishi', 'talma');

-- 4) Borrado. Solo ejecutarlo cuando los conteos del paso 3 coincidan con lo esperado.
SET SQL_SAFE_UPDATES = 0;
DELETE FROM taxi
WHERE COALESCE(LOWER(TRIM(codusuario)), '') NOT IN ('movilbus', 'cgacela', 'mitsubishi', 'talma');

-- 5) Accesos huérfanos en servermobile: usuarios de conductor/turismo/rutas/transmisión cuya ficha ya no existe.
--    Ejecutar SOLO en la base donde esté la tabla servermobile que contiene a estos conductores
--    (si servermobile está en otra base, copiar el resultado del primer SELECT a esa base).
--    Solo toca esos tipos (letra o palabra): no toca clientes ni pasajeros.
SELECT s.id, s.loginusu, s.servidor, s.tipo
FROM servermobile s
WHERE s.tipo IN ('conductor', 'turismo', 'rutas', 'transmision', 'C', 'T', 'U', 'R', 'c', 't', 'u', 'r')
  AND s.loginusu IN (SELECT login FROM taxi_respaldo_depuracion)
  AND s.loginusu NOT IN (SELECT login FROM taxi WHERE login IS NOT NULL);   -- vista previa

DELETE s FROM servermobile s
WHERE s.tipo IN ('conductor', 'turismo', 'rutas', 'transmision', 'C', 'T', 'U', 'R', 'c', 't', 'u', 'r')
  AND s.loginusu IN (SELECT login FROM taxi_respaldo_depuracion)
  AND s.loginusu NOT IN (SELECT login FROM taxi WHERE login IS NOT NULL);
SET SQL_SAFE_UPDATES = 1;

-- 6) Comprobación: solo deben quedar las 4 empresas.
SELECT COALESCE(LOWER(TRIM(codusuario)), '(sin empresa)') AS empresa, COUNT(*) AS fichas
FROM taxi GROUP BY COALESCE(LOWER(TRIM(codusuario)), '(sin empresa)') ORDER BY fichas DESC;
