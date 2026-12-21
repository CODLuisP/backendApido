-- Reversa de servermobile_tipo_texto.sql: vuelve a las letras. La columna se deja en VARCHAR(20)
-- (las letras caben y así no se pierde nada). Las APIs y apps aceptan letras y palabras.
SET SQL_SAFE_UPDATES = 0;
UPDATE servermobile
SET tipo = CASE LOWER(TRIM(tipo))
    WHEN 'cliente' THEN 'n'
    WHEN 'conductor' THEN 'c'
    WHEN 'turismo' THEN 't'
    WHEN 'rutas' THEN 'u'
    WHEN 'transmision' THEN 'r'
    WHEN 'pasajero' THEN 'p'
    WHEN 'pasajeroruta' THEN 'm'
END
WHERE LOWER(TRIM(tipo)) IN ('cliente','conductor','turismo','rutas','transmision','pasajero','pasajeroruta');
SET SQL_SAFE_UPDATES = 1;

SELECT tipo, COUNT(*) AS filas FROM servermobile GROUP BY tipo ORDER BY filas DESC;
-- Respaldo completo, por si hiciera falta: servermobile_respaldo_tipo
