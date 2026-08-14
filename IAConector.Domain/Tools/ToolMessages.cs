namespace IAConector.Domain.Tools;

public static class ToolMessages {
    public class StaticDataAnnotations {
        public const string Required = "El campo {0} es requerido.";
        public const string IsRequired = "Este campo es requerido.";
        public const string StringLength = "El campo {0} debe contener entre {2} y {1} caracteres.";
        public const string MaxLength = "El campo {0} debe contener máximo {1} caracteres.";
        public const string MinLength = "El campo {0} debe contener mínimo {1} caracteres.";
        public const string TenancyNameRegex = "El campo {0} sólo debe contener caracteres alfanúmericos sin espacios.";
        public const string InvalidFormat = "El formato para el campo {0} es inválido.";
        public const string DataFormatStringByDate = "{0:dd-MM-yyyy}";
        public const string DataFormatRegularExpressionValidInputString = @"^[^()\\/<>:*?!""|]+$";
        public const string DataFormatRegularExpressionValidInputPassword = @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,}$";
        public const string RegularExpressionChileRut = @"^\d{1,2}(\.\d{3})*-[\dkK]$";
        public const string DataFormatDecimal = "{0:N2}";
        public const string DataFormatWholeNumber = "{0:N}";
        public const string InvalidEmail = "El campo {0} posee una dirección de correo inválida.";
        public const string Range = "El campo {0} debe contener un rango  entre {1} y {2}";
        public const string InvalidField = "El campo {0} es invalido";
        public const string Compare = "El campo {1} y el campo {0} no son iguales";
        public const string ErrorMessageValidInputString = "El campo no admite los siguientes caracteres especiales: ()\\/<>:*?!\"| ";
        public const string ErrorMessageValidInputPassword = "Mínimo 8 caracteres con al menos una letra en minúscula, una letra en mayúscula y un número.";
        public const string ErrorMessageChileRut = "Formato de RUT inválido";
        public const string GreaterThan = "El campo {0} debe ser mayor que {1}";
        public const string RegularExpressionValidEmail = @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$";
        public const string ErrorMessageValidEmail = "El campo {0} debe contener una dirección de correo válida.";

    }//End Class

    public class InformationToUser {
        public const string DataNotFound = "No se encontraron datos con el criterio de búsqueda.";
        public const string DataIsNull = "Ingrese un criterio de búsqueda para obtener resultados.";
        public const string PlaceHolderToSearch = "Ingrese su criterio de búsqueda y presione Enter.";
        public const string SuccessSave = "Se han guardado sus cambios.";
        public const string CantUpdateData = "No se logró actualizar la información, intente el proceso nuevamente.";
        public const string ErrorInternalServer = "Detalle del error no enviado por el servidor.";
        public const string TheRecordAlreadyExist = "El registro ya existe.";
        public const string TheRecordNotExist = "El registro no existe o fue eliminado por otro usuario.";
        public const string RecordExistInAnotherModule = "El registro no puede ser eliminado ya que está siendo usado en otro módulo.";
        public const string ModificationNotAlowed = "El registro no puede ser modificado, esta siendo utilizado por otro modulo";
        public const string CompanyIsNotSelected = "Empresa no seleccionada, por favor escoja una empresa e intente el proceso nuevamente.";
        public const string RecordsNotAvailable = "No hay registros disponibles.";
        public const string NotAuthorizedContactYourAdministrator = "No tienes permisos para insertar este registro, por favor contacte a su Administrador.";
        public const string UserAlreadyExistInCompany = "Este usuario ya existe para la empresa seleccionada.";
        public const string SuccessSaveCurrencyAdded = "La moneda ha sido añadida.";
        public const string SuccessDelete = "Se ha eliminado el registro.";
        public const string UnrealizedOperation = "Operación no realizada, intente el proceso nuevamente.";
        public const string InvalidFile = "La extensión del archivo es inválida.";
        public const string MaximumFileSize = "El tamaño del archivo no puede ser superior a 100 Kb.";
        public const string ConcurrencyMessage = "El registro actual ha sido Modificado o Eliminado por otro usuario.";
        public const string PasswordAndConfirmationPasswordIsNotTheSame = "La Contraseña y la confirmación de la contraseña no son iguales, verifique e intente nuevamente.";
        public const string LoginSuccess = "Usuario logeado con éxito.";
        public const string LoginError = "Credenciales inválidas, verifique e intente nuevamente.";
        public const string SessionClosed = "Se ha cerrado la Sesión";
        public const string TenantNotDetected = "No se ha detectado ningun Tenant para ejecutar este proceso.";
        public const string ErrorContactYourAdministrator = "Ha ocurrido un error, si este persiste por favor comuníquese con su administrador.";
        public const string InvalidToken = "Token no válido.";
    }//End Class
}