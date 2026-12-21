-- Reversa de taxi_modulos.sql. El recorte de espacios del DNI no se deshace (no hace daño);
-- los valores anteriores están en taxi_respaldo_modulos.
DROP INDEX ix_taxi_dni ON taxi;
ALTER TABLE taxi DROP COLUMN modulos;
