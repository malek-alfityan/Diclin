-- Schema query used by generate.ps1 to feed generate_diagrams.py
SET NOCOUNT ON;
SELECT 'C', c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE,
       ISNULL(CAST(c.CHARACTER_MAXIMUM_LENGTH AS varchar(10)), ''),
       ISNULL(CAST(c.NUMERIC_PRECISION AS varchar(10)), ''),
       ISNULL(CAST(c.NUMERIC_SCALE AS varchar(10)), ''),
       c.IS_NULLABLE, c.ORDINAL_POSITION
FROM INFORMATION_SCHEMA.COLUMNS c
JOIN sys.tables t ON t.name = c.TABLE_NAME
WHERE c.TABLE_NAME <> '__EFMigrationsHistory';
SELECT 'P', t.name, c.name, '', '', '', '', '', 0
FROM sys.indexes i
JOIN sys.tables t ON t.object_id = i.object_id
JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.is_primary_key = 1;
SELECT 'F', tp.name, cp.name, tr.name, cr.name, '', '', '', 0
FROM sys.foreign_key_columns f
JOIN sys.tables tp ON tp.object_id = f.parent_object_id
JOIN sys.columns cp ON cp.object_id = f.parent_object_id AND cp.column_id = f.parent_column_id
JOIN sys.tables tr ON tr.object_id = f.referenced_object_id
JOIN sys.columns cr ON cr.object_id = f.referenced_object_id AND cr.column_id = f.referenced_column_id;
SELECT 'U', t.name, c.name, '', '', '', '', '', 0
FROM sys.indexes i
JOIN sys.tables t ON t.object_id = i.object_id
JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.is_unique = 1 AND i.is_primary_key = 0
  AND (SELECT COUNT(*) FROM sys.index_columns x WHERE x.object_id = i.object_id AND x.index_id = i.index_id) = 1;
