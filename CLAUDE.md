# IAConector: reglas para agentes

Lee `docs/ARCHITECTURE.md` y `docs/CODE-STYLE.md` antes de cambiar código.

## Lo que rompe la compilación o las pruebas
- Nombres según `.editorconfig`: campos privados, constantes privadas y `static readonly` privados con prefijo `_` en camelCase (`private const int _maxRetries = 3;`); interfaces con `I`; tipos y miembros en PascalCase. `dotnet build` falla si no (IDE1006 como error).
- Cero comentarios en el código de producción, ni `//` ni `///`. La prueba `ProductionCodeCommentsTests` lo revisa. En las pruebas, solo comentarios breves sobre hechos estables.

## Antes de dar algo por terminado
- `dotnet build IAConector.sln` sin errores.
- `dotnet test` desde `IAConector.Tests` en verde.

## Otras reglas
- Código e identificadores en inglés, autodescriptivos. Documentación y textos que ve el usuario en español neutro con tuteo.
- Solo dependencias con licencia libre para uso comercial (MIT, Apache-2.0, BSD), revisadas en la versión exacta.
- No abrir puertos TCP salvo que un canal con webhook lo necesite.
- Commits sin Co-Authored-By ni menciones a herramientas de IA.
