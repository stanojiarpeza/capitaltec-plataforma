-- Solo consulta, no cambia nada. Muestra nombres que aparecen con más de un código.
SELECT 'persona' AS tabla, lower(trim(nombre)) AS nombre, string_agg(id_persona, ', ') AS codigos
  FROM core.personas GROUP BY 2 HAVING count(*) > 1
UNION ALL
SELECT 'cliente', lower(trim(nombre)), string_agg(id_cliente, ', ')
  FROM core.clientes GROUP BY 2 HAVING count(*) > 1
UNION ALL
SELECT 'trabajo', lower(trim(titulo)), string_agg(codigo, ', ')
  FROM core.trabajos GROUP BY 2 HAVING count(*) > 1
ORDER BY 1, 2;

-- Usuarios cuya persona ya no existe (hay que volver a asignarla en Usuarios y roles).
SELECT user_name AS usuario, id_persona AS persona_que_falta
  FROM core.usuarios u
 WHERE id_persona IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM core.personas p WHERE p.id_persona = u.id_persona);
