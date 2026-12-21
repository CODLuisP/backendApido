-- servermobile.tipo: de una letra a una palabra.
--   n -> cliente       c -> conductor      t -> turismo       u -> rutas
--   r -> transmision   p -> pasajero       m -> pasajeroruta
--
-- ORDEN (importante):
--   1) Ejecutar los pasos 0 a 3 (respaldo y ampliar la columna). Es seguro con las apps y APIs actuales.
--   2) Desplegar los backends móviles (VelsatMobileDo, velsatmobilestatic, MobileUrbano, backendmobilesr)
--      y el backend web (backendApido). Aceptan letras y palabras.
--   3) Recién entonces ejecutar el paso 4 (convertir las filas). Antes de eso, un backend central
--      sin actualizar fallaría al leer una palabra.
--
-- Ejecutar en cada base que tenga la tabla servermobile (la central de velsat.pe y, si la tienen,
-- las de urbano y sub.velsat.pe).

-- 0) Ver cómo está definida la columna
SHOW COLUMNS FROM servermobile LIKE 'tipo';

-- 1) Respaldo
CREATE TABLE servermobile_respaldo_tipo (PRIMARY KEY (id)) AS SELECT * FROM servermobile;

-- 2) Valores actuales (cualquier valor que no sea una de las 7 letras NO se convierte: revisarlo)
SELECT tipo, COUNT(*) AS filas FROM servermobile GROUP BY tipo ORDER BY filas DESC;

-- 3) Ampliar la columna. Si el paso 0 mostró Null = YES, cambiar NOT NULL por NULL y
--    conservar el valor por defecto que tuviera.
ALTER TABLE servermobile MODIFY COLUMN tipo VARCHAR(20) NOT NULL;

-- 4) Convertir (solo después de desplegar los backends)
SET SQL_SAFE_UPDATES = 0;
UPDATE servermobile
SET tipo = CASE LOWER(TRIM(tipo))
    WHEN 'n' THEN 'cliente'
    WHEN 'c' THEN 'conductor'
    WHEN 't' THEN 'turismo'
    WHEN 'u' THEN 'rutas'
    WHEN 'r' THEN 'transmision'
    WHEN 'p' THEN 'pasajero'
    WHEN 'm' THEN 'pasajeroruta'
END
WHERE LOWER(TRIM(tipo)) IN ('n','c','t','u','r','p','m');
SET SQL_SAFE_UPDATES = 1;

-- 5) Verificar
SELECT tipo, COUNT(*) AS filas FROM servermobile GROUP BY tipo ORDER BY filas DESC;
