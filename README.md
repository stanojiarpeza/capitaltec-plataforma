# CapitalTec · Plataforma de gestión y tableros de control

Implementación por MVP según la **Especificación funcional (FSD) v1.0**, el documento *Gestión de comités y tableros de control por frente* v3.1, la *Plantilla Piloto de Matrices* v3.1, el prototipo de tableros v3.1, la EDT v1.0 y la arquitectura de referencia v1.1.

**Esta versión: MVP 4B** · incluye los MVP 0 a 4B y el despliegue con Docker (sección 12).

| MVP | Contenido |
| --- | --- |
| 0 | Acceso seguro (MFA, roles, auditoría), maestros, parámetros y carga inicial de la plantilla |
| 1 | Cuadro de asignación, Hoja de Tareas, tablero de Especialistas, alertas y cortes |
| 2 | Mesa de ayuda: tickets, SLA, pausas y tableros de Infraestructura y Soporte |
| 3 | Proyectos, backlog por cliente, línea base y tablero de Proyectos Estratégicos |
| 4A | Ítems de Infraestructura y Calidad, acuerdos y agenda de comité, tablero de Calidad |
| 4B | Disponibilidad y uptime, bolsa mensual de horas y tablero Consolidado |

Inicio rápido con Docker: `cp .env.example .env`, cambie las claves y ejecute `docker compose up -d --build`; la web queda en `http://localhost:8080`.

| Capa | Tecnología |
| --- | --- |
| Backend | ASP.NET Core Web API · **.NET 10 LTS** (RNF-12) · EF Core 10 + Npgsql · ASP.NET Core Identity · ClosedXML |
| Base de datos | PostgreSQL 16 (esquemas `core` e `historico`) |
| Frontend | React 18.3.1 · Vite 6.3.5 (SWC) · React Router 6.30.1 · Bootstrap 5.3.7 (SCSS) · qrcode.react |

```
capitaltec-plataforma/
├── backend/   CapitalTec.Plataforma.sln → src/CapitalTec.Api
└── frontend/  Vite + React
```

---

## 1. Requisitos en la computadora

| Programa | Cómo instalarlo en Windows |
| --- | --- |
| .NET 10 SDK | `winget install Microsoft.DotNet.SDK.10` |
| PostgreSQL 16 | Instalador de EDB (usuario `postgres`) |
| Node.js 22 o superior | nodejs.org |

Después de instalar .NET 10, cierre y vuelva a abrir VS Code.

## 2. Backend

### 2.1 Credenciales (RF-SEG-09: ninguna credencial en el código ni en appsettings)

En desarrollo, las credenciales se guardan con **user-secrets**, fuera del proyecto. Desde `backend/src/CapitalTec.Api`:

```powershell
dotnet user-secrets set "ConnectionStrings:Plataforma" "Host=localhost;Port=5432;Database=capitaltec;Username=postgres;Password=postgres"
dotnet user-secrets set "Inicial:ContrasenaAdministrador" "Admin#Capital2026"
```

Cambie `Password=postgres` por la contraseña de su PostgreSQL. La segunda línea es la contraseña del primer usuario `admin` (mínimo 10 caracteres, con mayúscula, minúscula, número y símbolo). Si no la define, se genera una al azar y se muestra **una sola vez** en la consola.

En AWS, estas mismas claves las entrega AWS Secrets Manager como variables de entorno (`ConnectionStrings__Plataforma`).

### 2.2 Ejecutar

```powershell
cd backend/src/CapitalTec.Api
dotnet run
```

En el primer arranque, la API:

1. Crea la base `capitaltec` y sus tablas en el esquema `core`.
2. Protege la tabla de auditoría con un trigger: no se puede modificar, borrar ni vaciar (RF-SEG-08).
3. Crea los 7 roles del FSD y el usuario `admin`.
4. Carga los parámetros base de RF-MAE-08 (160 h al mes, jornada de 8 h, umbrales de ejemplo).

Queda escuchando en **http://localhost:5080**.

## 3. Frontend

```powershell
cd frontend
npm install
npm run dev
```

Abra **http://localhost:5173**.

## 4. Primer uso (criterio de salida del MVP 0)

1. **Ingrese** con `admin` y la contraseña del paso 2.1.
2. **Configure el segundo factor**: escanee el código QR con Google Authenticator o Microsoft Authenticator e ingrese el código de 6 dígitos. Sin segundo factor no se accede (RF-SEG-02).
3. **Carga inicial**: suba `CapitalTec_Plantilla_Piloto_Matrices_v3.1.xlsx`. Se cargan catálogos (incluidos los códigos ADM-), parámetros, matriz impacto × urgencia, horas por estado, feriados, plazos de remediación, personas, clientes, servicios, matriz SLA y servidores, con un informe de rechazos por fila (RF-MAE-09).
4. **Usuarios y roles**: cree a Juan Ramirez (Coordinador), a los líderes de frente con sus frentes, a la Gerencia y a la mesa de ayuda.
5. **Auditoría**: revise los inicios de sesión, la carga y los cambios con su valor anterior y nuevo.

Con la plantilla v3.1 deberían cargarse 9 personas, 5 clientes, 6 servicios, 19 compromisos SLA y 3 servidores. El parámetro "Siguiente ID de ticket" aparece como rechazado a propósito: el correlativo lo genera la plataforma.

## 5. Qué cubre el MVP 0

| Requisito | Cómo se cumple |
| --- | --- |
| RF-SEG-01 HTTPS | En producción: redirección a HTTPS y HSTS en la API; certificado en CloudFront/ACM (arquitectura v1.1). |
| RF-SEG-02 MFA | Contraseña + código TOTP de aplicación autenticadora. Configuración obligatoria en el primer ingreso. |
| RF-SEG-03 Usuarios | Crear, editar, desactivar y reactivar. No existe borrado. |
| RF-SEG-04 Roles en la API | Políticas por rol en cada endpoint (`Seguridad/Roles.cs`), según la sección 7 del FSD. |
| RF-SEG-05 Sesión | Cookie HttpOnly y SameSite=Strict que expira tras 30 min de inactividad (configurable). |
| RF-SEG-06 Bloqueo | 5 intentos fallidos (contraseña o código) bloquean la cuenta 15 min (configurable). |
| RF-SEG-07 Auditoría | Inicios de sesión, fallos, bloqueos, cambios de datos con valor anterior y nuevo, cambios de rol y cargas; con usuario, fecha, hora e IP. |
| RF-SEG-08 Auditoría inalterable | Sin endpoint de edición; trigger en PostgreSQL que impide UPDATE, DELETE y TRUNCATE. |
| RF-SEG-09 Secretos | user-secrets en desarrollo; AWS Secrets Manager en producción. |
| RF-MAE-01 a 06 | Personas, clientes y contratos, servicios, matriz SLA (aprueba la Gerencia), servidores y feriados. |
| RF-MAE-07 | Catálogos cerrados editables solo por Administrador y Coordinador. |
| RF-MAE-08 | Parámetros con estado Ejemplo o Aprobado. |
| RF-MAE-09 | Carga desde la plantilla v3.1 con informe de rechazos. |

## 6. Decisiones y puntos abiertos

| Tema | Qué se hizo | Quién confirma (FSD sección 13) |
| --- | --- | --- |
| Versión de .NET | .NET 10 LTS, la recomendación del FSD (RNF-12). | Carlos Gonzales y Luis Moreno |
| Proveedor de identidad | MFA con ASP.NET Core Identity mientras se decide entre Amazon Cognito o el IdP corporativo. Cambiarlo afecta solo al inicio de sesión. | Carlos Gonzales y Luis Moreno |
| Esquema de base de datos | Se crea al arrancar (`EnsureCreated`). Antes de producción se reemplaza por migraciones de EF Core. | Líder Técnico |
| Despliegue en AWS | Pendiente: subdominio, CloudFront, WAF, Secrets Manager y RDS (EDT 9.1.5). | Luis Moreno |

## 7. MVP 1 · Cuadro de asignación, Hoja de Tareas y tablero de Especialistas

Módulos MOD-03, MOD-04 y, en su parte de Especialistas, MOD-12, MOD-13 y MOD-14 (FSD, sección 12).

### 7.1 Actualizar desde el MVP 0

1. Detener backend y frontend (Ctrl + C en cada terminal).
2. Reemplazar las carpetas `backend` y `frontend` por las nuevas (los user-secrets se conservan: están fuera del proyecto).
3. `dotnet run` en `backend/src/CapitalTec.Api`. Al arrancar, la API agrega a la base `capitaltec` solo las tablas nuevas
   (trabajos, asignaciones, hoja de tareas, capacidad y el esquema `historico` de cortes) y los parámetros nuevos. No borra datos.
4. `npm run dev` en `frontend`.
5. Volver a subir la plantilla v3.1 en **Carga inicial**: ahora también carga el registro de trabajos (MAT_Tickets, MAT_Items,
   PRY_Actividades), el Cuadro de asignación (ASG_Asignaciones), la Hoja de Tareas (HT_Tareas) y la capacidad (CAP_Capacidad).
   Es repetible: no duplica.
6. Crear usuarios de prueba en **Usuarios y roles**: un líder de frente (con su frente) y un especialista vinculado a su persona
   (por ejemplo P009). Cada uno activa su MFA en su primer ingreso.

### 7.2 Qué cubre

| Requisito | Dónde |
|---|---|
| RF-ASG-01 a 08 | Cuadro de asignación (P-07), ficha de la asignación (nivel 3), exportación |
| RF-HT-01 a 10 | Hoja de Tareas (P-06): calendario, registro, validación 0,50 / 0,25, columnas derivadas, copiar día anterior, corrección autorizada en mes cerrado, exportación |
| RF-COR-01 a 06 | Corte diario automático (hora del parámetro), mensual al cierre de mes, manual o de comité; esquema `historico` de solo inserción; tablero desde un corte; bitácora en la ficha |
| RF-TAB-07 (y 02, 03, 04, 06, 08, 09, 10 para este tablero) | Tablero de Especialistas con niveles 2 y 3, selector en línea / corte, calidad del dato, ficha técnica, filtros en la URL, exportación |
| RF-ALE-02, 04, 06 | Bandeja de alertas en Inicio con filtro y enlace; umbrales en parámetros |
| RN-07 a 11, 13, 14, 17 a 19 | Servicios/Calculos.cs y ServicioEspecialistas.cs (mismas fórmulas que la plantilla v3.1) |

### 7.3 Pendientes del MVP 1

- RF-ALE-05 (deseable): resumen diario por correo con Amazon SES, cuando exista la cuenta de AWS.
- RF-COR-02: hora del corte de cada comité (actividad A24). Hoy se hace como corte de comité manual.
- RF-COR-07: política de retención de cortes (por definir); hoy no se elimina ninguno.
- Criterio de salida: dos semanas de registro diario en la plataforma con cumplimiento medido.

## 8. MVP 2 · Tickets, SLA y tableros de Infraestructura y Soporte

### 8.1 Actualizar desde el MVP 1
Igual que antes: reemplazar `backend` y `frontend`, `dotnet run` (agrega las tablas de tickets sin borrar datos), `npm install` y `npm run dev`,
y volver a subir la plantilla v3.1 en **Carga inicial**: ahora migra MAT_Tickets (con sus pausas) al módulo de tickets.

### 8.2 Qué cubre
| Requisito | Dónde |
|---|---|
| RF-TCK-01 a 12 | Mesa de ayuda (P-08) y ficha del ticket (P-09): correlativo con secuencia de PostgreSQL, datos obligatorios, prioridad por matriz, derivación, asignación que crea filas en el Cuadro, transiciones cerradas, fechas canónicas, pausas, reapertura, cancelación, seguridad y vínculos |
| RF-SLA-01 a 06 | ServicioTickets.cs: compromiso aplicable, fecha objetivo no editable, 7×24 y 5×8 hábil (09:00 a 17:00, sin feriados), % consumido con semáforo, cumplimiento por ID, métricas con mediana y P90, fecha comprometida original y vigente |
| RF-ALE-01 | Alertas de tickets en la bandeja de Inicio, en la mesa de ayuda y en los tableros |
| RF-TAB-01 a 04, 06, 08 a 10 | Tableros de Infraestructura y de Mantenimiento y Soporte con niveles 2 y 3, cortes y calidad del dato |

Prueba del FSD: un ticket recibido el viernes a las 16:00 con 4 h hábiles vence el lunes a las 12:00.

### 8.3 Pendientes del MVP 2
- RF-TCK-16 (deseable): problemas con ciclo de vida propio. Hoy un ticket se vincula a un ID de problema.
- Disponibilidad, uptime, vulnerabilidades, respaldos y bolsa de horas: se muestran como "MVP 4" en los tableros.

## 9. MVP 3 · Proyectos, backlog por cliente y tablero de Proyectos Estratégicos

### 9.1 Actualizar desde el MVP 2
Igual que antes: reemplazar `backend` y `frontend`, `dotnet build` y `dotnet run` (agrega las tablas de proyectos sin borrar datos),
`npm install` y `npm run dev`, y volver a subir la plantilla v3.1 en **Carga inicial**: ahora migra PRY_Proyectos y PRY_Actividades.

### 9.2 Qué cubre
| Requisito | Dónde |
|---|---|
| RF-PRY-01 | Proyectos PRY- (correlativo del sistema) con cliente, sponsor, responsable, estado y línea base; sin línea base aprobada no pasan a En ejecución ni admiten actividades en curso |
| RF-PRY-02 | Backlog BKL-&lt;cliente&gt;: uno por cliente, se crea con su primer requerimiento; cada RQ- es una actividad del backlog |
| RF-PRY-03 | Operación recurrente OPS-&lt;frente&gt; como proyecto interno |
| RF-PRY-04 | Actividades ACT- por grupo: fechas planificadas bloqueadas tras la línea base, inicio real, fin estimado con motivo, fin real, horas por completar y % de avance |
| RF-PRY-05 | Aprobación y cambio de línea base con acuerdo de comité (ACU-…) y motivo; cada versión se guarda completa y no se borra |
| RF-PRY-06 | ServicioProyectos.cs: mismas fórmulas de PRY_Proyectos y PRY_Actividades (horas plan del Cuadro, reales de la Hoja de Tareas, desvío, fin proyectado, horas ganadas, exceso, avance ponderado) |
| RF-PRY-07 | Cronograma de línea base frente a estimado en la ficha del proyecto y en el tablero |
| RF-TCK-13 | Requerimiento de cliente (contrato, solicitud, necesidad, fecha esperada) con su flujo Recibido → … → Cerrado; un ticket de tipo Requerimiento pasa al backlog con un botón |
| RF-TCK-14, RN-21 | "Calificar como proyecto" desde un ticket o un requerimiento: quién, cuándo, justificación y PRY- creado, vinculados |
| RF-ALE-03 (proyectos) | Alertas de actividad vencida, en riesgo, sin actualizar (parámetro de días) y proyecto sin línea base, en Inicio y en el tablero |
| RF-TAB-01 a 04, 06, 08 a 10 | Tablero de Proyectos Estratégicos (P-19) con excepciones, indicadores, portafolio, desvío, bloqueos y decisiones, carga de 6 semanas, OKR, calidad del dato, cortes y ficha técnica |

### 9.3 Pendientes del MVP 3
- El acuerdo de comité se registra por su ID (ACU-…); el módulo de acuerdos con responsable, fecha y evidencia llega en el MVP 4.
- Vulnerabilidades y acuerdos vencidos (resto de RF-ALE-03) llegan con el MVP 4.

## 10. MVP 4A · Ítems de Infraestructura y Calidad, acuerdos de comité y tablero de Calidad

### 10.1 Actualizar desde el MVP 3
Reemplazar `backend` y `frontend`, `dotnet build` y `dotnet run` (agrega las tablas de ítems y acuerdos sin borrar datos),
`npm install` y `npm run dev`, y volver a subir la plantilla v3.1: ahora migra MAT_Items y ACU_Acuerdos.

### 10.2 Qué cubre
| Requisito | Dónde |
|---|---|
| RF-ITM-01, 02 | Ítems ITM- (correlativo del sistema); vulnerabilidades con fecha límite de remediación según la severidad (parámetro) |
| RF-ITM-03 | Hallazgos y acciones con origen, severidad, causa raíz y control ISO/IEC 27001:2022; no se terminan sin causa raíz |
| RF-ITM-04 | Verificación de eficacia con evidencia; si no es eficaz, se reabre o se crea una acción nueva vinculada |
| RF-ITM-05, RF-TCK-11 | El hallazgo de un posible incidente debe existir; el tablero de Calidad muestra los tickets sin hallazgo |
| RF-TCK-15, RN-22 | Una iniciativa interna nace en Propuesta y avanza solo con un acuerdo de comité registrado |
| RF-ACU-01, 02 | Acuerdos ACU-<comité>-000 con acta, responsable, fecha original y vigente, estado y evidencia obligatoria al cumplirse; los de la plantilla quedan como migrados |
| RF-ACU-03, 04 | Agenda por excepción de cada comité: vencidos, en riesgo, bloqueados, sobreasignaciones, decisiones pendientes y acuerdos abiertos; se imprime o exporta |
| RF-PRY-05 | La línea base de un proyecto ahora exige un acuerdo registrado en Comités y acuerdos |
| RF-ALE-03 | Alertas de ítem vencido, vulnerabilidad fuera de plazo, eficacia pendiente y acuerdo vencido |
| RF-TAB-01 a 04, 06 | Tablero de Calidad y Mejora Continua con excepciones, indicadores, paneles, calidad del dato por responsable, cortes y ficha técnica; vulnerabilidades en el tablero de Infraestructura |

## 11. MVP 4B · Disponibilidad y uptime, bolsa mensual de horas y tablero Consolidado

- **MOD-10 Disponibilidad (P-13, `/disponibilidad`)**: eventos EVD- por servidor (inicio, fin, tipo, causa, ticket). Un evento que cruza de mes se guarda en tramos (RF-UPT-04). Uptime mensual por servidor con las fórmulas de UPT_Uptime (RN-15, RN-16): minutos del periodo, mantenimiento excluido (solo si el contrato lo permite), indisponibilidad, margen y situación (Cumple, En riesgo, Incumple). Serie de seis meses (RF-UPT-05). Registra el líder de Infraestructura; corrige o anula con motivo.
- **MOD-11 Bolsa (P-14, `/bolsa`)**: RN-12 sobre las H/H de la Hoja de Tareas de los tickets de Mantenimiento y Soporte, por mes de cierre y en orden cronológico de cierre. Calificación por ticket: Dentro de la bolsa, Parcial, Horas adicionales o Pendiente de cierre. Reporte por cliente y mes exportable a Excel y CSV.
- **Tableros de Infraestructura y Soporte**: indicadores reales de disponibilidad, uptime y bolsa (antes "MVP 4B"). Respaldos queda sin fuente hasta definir la herramienta (A48).
- **Consolidado (P-16, `/tableros/consolidado`)**: sin datos propios (RF-TAB-05). Indicadores, semáforo por frente, KRI, excepciones por frente, carga entre frentes y decisiones pendientes del comité; todo enlaza al tablero o a la ficha.
- Carga inicial: migra REG_Disponibilidad. Cortes: guardan la clave `tablero_operacion`. Alertas: uptime en riesgo o incumplido y bolsa casi agotada o con horas adicionales.

## 12. Despliegue con Docker (QA)

Archivos: `docker-compose.yml`, `.env.example`, `backend/Dockerfile`, `frontend/Dockerfile` y `frontend/nginx.conf`.

```
cp .env.example .env          # cambie CLAVE_BD y CLAVE_ADMIN_INICIAL
docker compose up -d --build  # base PostgreSQL 16, API .NET 10 y web (nginx)
docker compose logs -f api    # espere "Now listening on: http://[::]:8080"
```

Abra `http://<servidor>:8080` y entre con `admin` y la clave de `CLAVE_ADMIN_INICIAL`. La API crea las tablas al arrancar; luego haga la carga inicial con la plantilla v3.1. Con HTTPS delante (balanceador o certificado), use `EXIGIR_HTTPS=true`.

## 13. Siguiente

Despliegue en el ambiente de QA, decisiones pendientes del MVP 4B (semáforo, correo de alertas, AWS, respaldos) y limpieza de roles de prueba.
