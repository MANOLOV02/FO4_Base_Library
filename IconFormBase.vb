''' <summary>
''' Formulario base del que heredan los formularios de las tres apps para tener los iconos de la UI.
''' Trae dos <see cref="System.Windows.Forms.ImageList"/> compartidos, uno por medida, y NADA MÁS.
''' </summary>
''' <remarks>
''' <para><b>Cómo se usa.</b> En el <c>.Designer.vb</c> del formulario, cambiar una línea:</para>
''' <code>
''' Inherits System.Windows.Forms.Form        →   Inherits FO4_Base_Library.IconFormBase
''' </code>
''' <para>A partir de ahí, en cualquier <c>Button</c>, <c>Label</c> o <c>TabPage</c> se elige
''' <c>ImageList = IconsSmall</c> y después el <c>ImageKey</c> del desplegable, que muestra las
''' miniaturas. Es el camino nativo del diseñador: se ve en el lienzo.</para>
'''
''' <para><b>Qué se gana.</b> Los bytes de los iconos viven UNA sola vez, en el <c>.resx</c> de este
''' formulario, dentro de la librería: un icono se cambia en un solo lugar y la app que hereda no
''' lleva ni un byte de imagen. Medido en un arnés de dos ensamblados: lib.dll 84 KB con los 57
''' iconos, app.dll 7 KB, cero <c>.resx</c> propio.</para>
'''
''' <para>Para agregar o cambiar un icono: se toca el PNG en <c>Resources\Icons\&lt;medida&gt;</c> y se
''' reimporta en el <c>ImageList</c> de ESTE formulario. Con eso cambia en las tres apps. Ver
''' <c>Resources\Icons\_LEEME.txt</c>.</para>
'''
''' <para><b>Este formulario tiene que quedar PELADO.</b> Sin controles, y sin tocar
''' <c>Size</c>, <c>Text</c>, <c>Icon</c>, <c>AutoScaleMode</c> ni <c>StartPosition</c> en el diseñador: todo eso lo
''' heredan los formularios derivados. Con cero controles no hay nada bloqueado ni movido en ellos,
''' que es la razón por la que este patrón no cambia el aspecto de nada.</para>
'''
''' <para><b>Los dos ImageList son <c>Protected</c>, no <c>Friend</c>.</b> El diseñador de VB
''' escribe <c>Friend WithEvents</c> por defecto, y <c>Friend</c> no cruza el límite de ensamblado:
''' desde Wardrobe Manager el campo no existiría. Está anotado también en el
''' <c>.Designer.vb</c>, que es donde el diseñador podría pisarlo.</para>
'''
''' <para><b>El costo.</b> <c>FO4_Base_Library</c> pasa a ser dependencia DE DISEÑO de cada
''' formulario que herede: si la librería no compila, esos formularios no abren en el diseñador.</para>
''' </remarks>
Public Class IconFormBase

    ''' <summary>The window's icon is the one of the app that opens it (<see cref="AppIcon"/>), also in a window of this library. Given when the window is made and never in the designer, which would keep a copy of it in each
    ''' form's .resx. A fixed dialog has none in its title bar and stays so.</summary>
    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        If Not DesignMode AndAlso ShowIcon AndAlso FormBorderStyle <> FormBorderStyle.FixedDialog AndAlso AppIcon.OfThisApp IsNot Nothing Then Icon = AppIcon.OfThisApp
        MyBase.OnHandleCreated(e)
    End Sub

End Class

''' <summary>The icon of the app that is running: the .ico its project declares (ApplicationIcon), which IconosCompartidos.targets puts inside its assembly. One file for the .exe, the taskbar and every window.</summary>
Public Module AppIcon

    Private ReadOnly _suyo As New Lazy(Of System.Drawing.Icon)(
        Function()
            Using s = Reflection.Assembly.GetEntryAssembly()?.GetManifestResourceStream("AppIcon.ico")
                Return If(s Is Nothing, Nothing, New System.Drawing.Icon(s))
            End Using
        End Function)

    ''' <summary>Nothing in an app whose project declares none: its windows have the icon they had.</summary>
    Public ReadOnly Property OfThisApp As System.Drawing.Icon
        Get
            Return _suyo.Value
        End Get
    End Property

End Module
