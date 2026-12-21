-- Servicios de la app por empresa. Ejecutar en la base gts de DigitalOcean (donde está taxi).
-- Cada empresa define qué servicios ofrece a sus conductores y cómo se llaman en el selector de la app.
--   modulo   = clave fija que decide qué pantalla abre la app: conductor | turismo | rutas
--   etiqueta = nombre que ve el conductor (p. ej. "Menores")
-- Una fila por (empresa, modulo). Si una empresa no tiene filas, la web ofrece solo "Servicios" (conductor)
-- y la app usa los nombres estándar hasta que la empresa cree los suyos.

CREATE TABLE servicio_empresa (
    id INT NOT NULL AUTO_INCREMENT,
    codusuario VARCHAR(50) NOT NULL,
    modulo VARCHAR(20) NOT NULL,
    etiqueta VARCHAR(60) NOT NULL,
    activo TINYINT(1) NOT NULL DEFAULT 1,
    PRIMARY KEY (id),
    UNIQUE KEY uq_servicio_empresa (codusuario, modulo)
);

-- movilbus: "Menores" (servicios normales), Turismo y Rutas. "Mayores" no es un servicio de la app.
INSERT INTO servicio_empresa (codusuario, modulo, etiqueta) VALUES
    ('movilbus', 'conductor', 'Menores'),
    ('movilbus', 'turismo', 'Turismo'),
    ('movilbus', 'rutas', 'Rutas');

-- ============ Ajuste de modulos de movilbus según su campo "tipo" ============
-- La carga inicial de taxi_modulos.sql usó solo las marcas turismo y ruta. En movilbus el campo "tipo" también cuenta:
--   tipo 'Turismo'     -> servicio turismo (aunque turismo = '0')
--   tipo 'Rutas'       -> servicio rutas
--   tipo 'Tdp Mayores' -> sin servicios en la app (no es un servicio de la app)
--   resto              -> turismo / rutas según sus marcas; si no tiene ninguna, conductor (Menores)
SELECT tipo, turismo, ruta, COUNT(*) AS conductores FROM taxi
WHERE LOWER(TRIM(codusuario)) = 'movilbus' AND (estado = 'A' OR turismo = '1')
  AND TRIM(dni) REGEXP '^[0-9]{8}$' AND (tipo IN ('Turismo', 'Rutas', 'Tdp Mayores'))
GROUP BY tipo, turismo, ruta;   -- vista previa

SET SQL_SAFE_UPDATES = 0;
UPDATE taxi
SET modulos = CASE
    WHEN tipo = 'Tdp Mayores' THEN '[]'
    ELSE CONCAT('[', COALESCE(NULLIF(CONCAT_WS(',',
            IF(turismo = '1' OR tipo = 'Turismo', '"turismo"', NULL),
            IF(ruta = '1' OR tipo = 'Rutas', '"rutas"', NULL)), ''), '"conductor"'), ']')
END
WHERE LOWER(TRIM(codusuario)) = 'movilbus' AND (estado = 'A' OR turismo = '1')
  AND TRIM(dni) REGEXP '^[0-9]{8}$';
SET SQL_SAFE_UPDATES = 1;
