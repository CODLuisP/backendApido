-- Ingreso de conductores por DNI: columna "modulos" y limpieza del DNI en la tabla taxi.
-- Ejecutar en la base gts de DigitalOcean (donde está la tabla taxi). Es seguro con las APIs y apps actuales:
-- solo agrega una columna y recorta espacios del DNI.
--
-- "modulos" guarda, como texto JSON, los servicios que el conductor ve en la app:
--   ["conductor"], ["turismo"], ["rutas"] o una combinación, p. ej. ["conductor","turismo"].

-- 0) Respaldo de las columnas que se tocan
CREATE TABLE taxi_respaldo_modulos (PRIMARY KEY (codtaxi)) AS
SELECT codtaxi, login, dni, estado, turismo, ruta FROM taxi;

-- 1) Columna nueva
ALTER TABLE taxi ADD COLUMN modulos TEXT NULL;

-- 2) DNI: quitar espacios y dejar NULL si queda vacío (la app compara sin espacios)
SET SQL_SAFE_UPDATES = 0;
UPDATE taxi SET dni = NULLIF(TRIM(dni), '') WHERE dni IS NOT NULL AND (dni = '' OR dni <> TRIM(dni));
-- Índice para buscar por DNI al iniciar sesión
CREATE INDEX ix_taxi_dni ON taxi (dni);

-- 3) Carga inicial de modulos, según como se usan hoy las fichas. Solo conductores activos
--    con DNI de 8 digitos y solo si todavía no tienen modulos. Los demas se completan cuando se registre su DNI:
--      ruta = '1'     -> "rutas"
--      turismo = '1'  -> "turismo"
--      ninguna de las dos -> "conductor"
--    Un conductor con ambas marcas recibe los dos servicios.
UPDATE taxi
SET modulos = CONCAT('[', CASE
        WHEN ruta = '1' OR turismo = '1'
            THEN CONCAT_WS(',', IF(turismo = '1', '"turismo"', NULL), IF(ruta = '1', '"rutas"', NULL))
        ELSE '"conductor"'
    END, ']')
WHERE modulos IS NULL AND (estado = 'A' OR turismo = '1')
  AND dni REGEXP '^[0-9]{8}$';  -- solo personas con DNI valido: los usuarios-equipo (p. ej. r16) no tienen DNI

-- 3b) Los usuarios de transmision (r16, etc.) comparten su ubicacion con el GPS del celular, no ven servicios y
--     no tienen DNI: no reciben modulos. Siguen entrando por usuario con servermobile (tipo 'transmision').
SET SQL_SAFE_UPDATES = 1;

-- 4) REPORTES para la campaña de DNI (solo lectura)
-- 4a) Resumen: cuántos conductores activos hay, cuántos sin DNI y cuántos con formato inválido
SELECT COUNT(*) AS activos,
       SUM(dni IS NULL) AS sin_dni,
       SUM(dni IS NOT NULL AND dni NOT REGEXP '^[0-9]{8}$') AS dni_invalido,
       SUM(modulos IS NULL) AS sin_modulos
FROM taxi WHERE estado = 'A' OR turismo = '1';

-- 4b) DNI con formato inválido (deben ser exactamente 8 dígitos)
SELECT codtaxi, codusuario, login, apellidos, dni
FROM taxi
WHERE (estado = 'A' OR turismo = '1') AND dni IS NOT NULL AND dni NOT REGEXP '^[0-9]{8}$'
ORDER BY codusuario, apellidos;

-- 4c) DNI repetidos entre conductores activos: cada uno impide entrar a sus dueños (error 409)
SELECT dni, COUNT(*) AS fichas, GROUP_CONCAT(codtaxi) AS codigos, GROUP_CONCAT(DISTINCT codusuario) AS empresas
FROM taxi
WHERE (estado = 'A' OR turismo = '1') AND dni IS NOT NULL
GROUP BY dni HAVING COUNT(*) > 1
ORDER BY fichas DESC;

-- 4d) Conductores sin DNI, por empresa
SELECT codusuario, COUNT(*) AS sin_dni
FROM taxi WHERE (estado = 'A' OR turismo = '1') AND dni IS NULL
GROUP BY codusuario ORDER BY sin_dni DESC;
