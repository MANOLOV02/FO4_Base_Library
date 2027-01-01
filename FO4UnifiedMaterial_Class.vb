' Version Uploaded of Fo4Library 3.2.0
Imports System.Collections.Concurrent
Imports System.ComponentModel
Imports System.Drawing.Design
Imports System.IO
Imports System.Reflection
Imports System.Text.Json
Imports MaterialLib
Imports MaterialLib.BaseMaterialFile
Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Helpers
Imports NiflySharp.Structs

<AttributeUsage(AttributeTargets.Property)>
Public Class BGSMOnlyAttribute
    Inherits Attribute
End Class

<AttributeUsage(AttributeTargets.Property)>
Public Class BGEMOnlyAttribute
    Inherits Attribute
End Class

' Which material type(s) a property applies to.
Public Enum FieldApplies
    Both = 0
    BGSM = 1
    BGEM = 2
End Enum

' Gate data-driven de una propiedad del grid:
'  - AppliesTo: se oculta cuando no aplica al tipo de material actual.
'  - Ventana de persistencia por tipo (Bgsm/Bgem Min/MaxExclusive): persistible si Version >= Min y < MaxExcl
'    para el tipo ACTUAL. Los dos pares son separados porque las props compartidas gatean a versiones
'    DISTINTAS en BGSM y en BGEM. Fuera de la ventana el campo queda DISABLED (read-only) en vez de editarse
'    hacia un layout que no lo va a serializar.
'  - EnabledWhen / VisibleWhen: predicados sobre la instancia que deshabilitan u ocultan (p.ej. EmittanceColor
'    con EmitEnabled=False, SkinTintColor solo con SkinTint=True).
'  - SkyrimOnly: visible solo en Skyrim.
Public Structure FieldGate
    Public AppliesTo As FieldApplies
    Public BgsmMinVersion As UInteger
    Public BgsmMaxExclusive As UInteger
    Public BgemMinVersion As UInteger
    Public BgemMaxExclusive As UInteger
    Public EnabledWhen As Func(Of FO4UnifiedMaterial_Class, Boolean)
    Public VisibleWhen As Func(Of FO4UnifiedMaterial_Class, Boolean)
    Public SkyrimOnly As Boolean
    ' Opción (b) Skyrim: el binario v2 no persiste el campo, pero el contenedor Skyrim SÍ
    ' (sidecar .bgsm.json + Save_To_Shader escribe los texset slots SSE 5/6). Cuando es True
    ' y el material es BGSM y Config_App.Current.Game = Skyrim, la ventana de versión NO
    ' deshabilita el campo. Solo aplica a BGSM (el sidecar es .bgsm.json; BGEM no lo necesita).
    Public BgsmSkyrimSidecarBypass As Boolean
End Structure

Public Class FO4UnifiedMaterialDescriptor
    Inherits CustomTypeDescriptor

    Private ReadOnly instance As FO4UnifiedMaterial_Class

    Public Sub New(parent As ICustomTypeDescriptor, instance As FO4UnifiedMaterial_Class)
        MyBase.New(parent)
        Me.instance = instance
    End Sub

    Public Overrides Function GetProperties(attributes As Attribute()) As PropertyDescriptorCollection
        Dim props As PropertyDescriptorCollection = MyBase.GetProperties(attributes)
        Return FilterProperties(props)
    End Function

    Public Overrides Function GetProperties() As PropertyDescriptorCollection
        Dim props As PropertyDescriptorCollection = MyBase.GetProperties()
        Return FilterProperties(props)
    End Function

    Private Function FilterProperties(props As PropertyDescriptorCollection) As PropertyDescriptorCollection
        Dim filtered As New List(Of PropertyDescriptor)()
        Dim currentType As Type = instance.Underlying_Material.GetType()
        Dim isBgsm = currentType Is GetType(BGSM)
        Dim isBgem = currentType Is GetType(BGEM)
        Dim version = instance.Underlying_Material.Version

        For Each prop As PropertyDescriptor In props
            Dim gate As FieldGate = Nothing
            Dim hasGate = FO4UnifiedMaterial_Class.FieldGates.TryGetValue(prop.Name, gate)

            Dim appliesTo As FieldApplies = FO4UnifiedMaterial_Class.AplicaA(prop)

            If appliesTo = FieldApplies.BGSM AndAlso Not isBgsm Then Continue For
            If appliesTo = FieldApplies.BGEM AndAlso Not isBgem Then Continue For

            Dim disabled As Boolean = False
            If hasGate Then
                If gate.SkyrimOnly AndAlso Config_App.Current.Game <> Config_App.Game_Enum.Skyrim Then Continue For
                If gate.VisibleWhen IsNot Nothing AndAlso Not gate.VisibleWhen(instance) Then Continue For
                ' Persistence window for the current material type → disable (read-only) when outside it.
                ' Excepción opción (b): en Skyrim el sidecar .bgsm.json + los slots SSE del texset
                ' persisten ciertos campos BGSM que la ventana v2 no cubre (Flow/Lighting).
                Dim sidecarBypass = gate.BgsmSkyrimSidecarBypass AndAlso isBgsm AndAlso
                                    Config_App.Current.Game = Config_App.Game_Enum.Skyrim
                Dim minVer = If(isBgem, gate.BgemMinVersion, gate.BgsmMinVersion)
                Dim maxExcl = If(isBgem, gate.BgemMaxExclusive, gate.BgsmMaxExclusive)
                If (version < minVer OrElse version >= maxExcl) AndAlso Not sidecarBypass Then disabled = True
                ' Capability gate → disable when the enabling flag is off.
                If gate.EnabledWhen IsNot Nothing AndAlso Not gate.EnabledWhen(instance) Then disabled = True
            End If

            If disabled Then
                filtered.Add(New ReadOnlyPropertyDescriptor(prop))
            Else
                filtered.Add(prop)
            End If
        Next

        Return New PropertyDescriptorCollection(filtered.ToArray())
    End Function
End Class

' Wraps a PropertyDescriptor to force it read-only in the grid (the "disabled" presentation for a
' field that the current Version cannot persist, or whose enabling flag is off). The value is still
' shown; it just can't be edited.
Public Class ReadOnlyPropertyDescriptor
    Inherits PropertyDescriptor

    Private ReadOnly inner As PropertyDescriptor

    Public Sub New(inner As PropertyDescriptor)
        MyBase.New(inner)
        Me.inner = inner
    End Sub

    Public Overrides ReadOnly Property IsReadOnly As Boolean
        Get
            Return True
        End Get
    End Property

    Public Overrides ReadOnly Property ComponentType As Type
        Get
            Return inner.ComponentType
        End Get
    End Property

    Public Overrides ReadOnly Property PropertyType As Type
        Get
            Return inner.PropertyType
        End Get
    End Property

    ' Reset BLOQUEADO, igual que Set. Delegar CanResetValue/ResetValue en el inner deja el comando `Reset`
    ' del PropertyGrid como via de ESCRITURA sobre un campo presentado como no editable: resetear la fila
    ' pisa el valor autorado con el default (p.ej. ResetSpecularColor lo lleva a blanco). Un campo read-only
    ' tiene que serlo por las dos vias.
    Public Overrides Function CanResetValue(component As Object) As Boolean
        Return False
    End Function

    Public Overrides Function GetValue(component As Object) As Object
        Return inner.GetValue(component)
    End Function

    Public Overrides Sub ResetValue(component As Object)
        ' Read-only: ignore resets from the grid.
    End Sub

    Public Overrides Sub SetValue(component As Object, value As Object)
        ' Read-only: ignore writes from the grid.
    End Sub

    Public Overrides Function ShouldSerializeValue(component As Object) As Boolean
        Return inner.ShouldSerializeValue(component)
    End Function
End Class

Public Class FO4UnifiedMaterialProvider
    Inherits TypeDescriptionProvider

    Private ReadOnly baseProvider As TypeDescriptionProvider

    Public Sub New()
        MyBase.New(TypeDescriptor.GetProvider(GetType(FO4UnifiedMaterial_Class)))
        baseProvider = TypeDescriptor.GetProvider(GetType(FO4UnifiedMaterial_Class))
    End Sub

    Public Overrides Function GetTypeDescriptor(objectType As Type, instance As Object) As ICustomTypeDescriptor
        Dim defaultDescriptor As ICustomTypeDescriptor = baseProvider.GetTypeDescriptor(objectType, instance)
        Return New FO4UnifiedMaterialDescriptor(defaultDescriptor, CType(instance, FO4UnifiedMaterial_Class))
    End Function
End Class

<TypeDescriptionProvider(GetType(FO4UnifiedMaterialProvider))>
Public Class FO4UnifiedMaterial_Class
    <Browsable(False)>
    Public Property Underlying_Material As MaterialLib.BaseMaterialFile = NewBgemNormalized()

    ' Requisito L: al CONSTRUIR el wrapper, normalizar a "" los 3 strings de BGEM que históricamente
    ' podían quedar sin inicializar (SpecularTexture/LightingTexture/GlowTexture). No se toca MaterialLib;
    ' la normalización vive aquí. (El SetDefaults actual ya los pone en "", esto es la garantía explícita.)
    Private Shared Function NewBgemNormalized() As BGEM
        Dim bgem As New BGEM()
        If bgem.SpecularTexture Is Nothing Then bgem.SpecularTexture = ""
        If bgem.LightingTexture Is Nothing Then bgem.LightingTexture = ""
        If bgem.GlowTexture Is Nothing Then bgem.GlowTexture = ""
        Return bgem
    End Function

    ' Dirty tracking via snapshot comparison. ClearDirty() captures a Clone of the current
    ' state; IsDirty() reports whether the wrapper has diverged from that snapshot via
    ' GetDifferences (which honors AreEquivalentGrayscaleScale tolerance for slot-equivalent
    ' palette scales). Net-zero round-trips (user edits then reverts) report clean because
    ' the comparison is against the snapshot, not a one-way "was ever touched" flag.
    ' Snapshot captured by the load/save paths (Deserialize / Save_To_* / Create_From_Shader);
    ' the editor doesn't need to mark dirty on user edits — the next IsDirty() check detects
    ' the diff automatically.
    Private _cleanSnapshot As FO4UnifiedMaterial_Class = Nothing

    ' Propiedades que NO viven en el archivo de material (.bgsm/.bgem) sino en el shader del NIF:
    ' Save_To_Bgsm/Bgem nunca las escribe (NifShaderType es campo transitorio, ver más abajo). Un
    ' cambio en ellas NO es una "modificación del material a guardar a archivo" — se persiste con el
    ' NIF en el guardado normal del proyecto. El gating de los botones "Save/Save As material" y de
    ' Revisa_Material (WM Editor_Form) las ignora vía IsMaterialFileDirty/AreEqualToMaterialFile. Sin archivo de material
    ' FO4 aplicado cambiar el shader type a mano NO marca el material como sucio; CON archivo el tipo es la cascada de
    ' los flags del material (ver NifShaderType), así que elegirlo cambia esos flags y ESOS sí lo marcan.
    ' GetDifferences / AreEqualTo (FaceGenComparator, diagnóstico de bake) SÍ las comparan — esa
    ' comparación quiere ver el tipo de shader. Hoy solo el shader type; ampliar con evidencia.
    ' pre-S7 (7-dic): + NifGlossiness, la glossiness CRUDA del bloque SSE (el archivo no la guarda: el .bgsm guarda Smoothness, que se compara).
    ' Evidencia: WmMismaEscenaGate --ola7g --sse [c1 particles save] (rojo desde la ola 7g por el material de prueba reusado de WM) y
    ' ParityGate material-shader-reuse [mat-glossiness-not-compared]. Queda Public: la grilla de propiedades de WM la muestra.
    Public Shared ReadOnly NifShaderOnlyPropertyNames As String() = {NameOf(NifShaderType), NameOf(NifGlossiness)}

    ''' <summary>Los campos solo-NIF PARA ESTE material. Es <see cref="NifShaderOnlyPropertyNames"/> más
    ''' <c>CastShadows</c> cuando el material es un <b>.bgem</b>.
    '''
    ''' <para>POR QUE NO PUEDE SER UNA LISTA FIJA. <c>CastShadows</c> vive en el ARCHIVO si el material
    ''' es un .bgsm, pero el .bgem NO TIENE ese campo: ahí el único lugar donde el dato existe es el bit
    ''' <c>Cast_Shadows</c> del shader del NIF. O sea que "esta propiedad se persiste con el material o con
    ''' el NIF" depende del TIPO de material, y una constante compartida no puede expresar eso.</para>
    '''
    ''' <para><b>El defecto que arregla.</b> Al dejar de ser <c>&lt;BGSMOnly&gt;</c>, la casilla CastShadows
    ''' pasó a verse también sobre un .bgem. Tildarla dejaba el editor de Wardrobe Manager en un estado SIN
    ''' SALIDA: <c>Revisa_Material</c> reconstruía el material desde el archivo, <c>Deserialize</c> volvía a
    ''' sembrar el bit desde el NIF (que todavía no lo tenía), <c>AreEqualToMaterialFile</c> veía la
    ''' diferencia y abortaba el guardado del proyecto con "Must save materials modification first" — un
    ''' pedido que el usuario no podía satisfacer por ningún camino, porque grabar el .bgem no persiste un
    ''' campo que el .bgem no tiene. La única salida era destildar la casilla.</para></summary>
    ''' <para>ES UNA FUNCION Y NO UNA PROPIEDAD, Y ESO NO ES ESTILO. <see cref="GetDifferences"/>
    ''' compara TODA propiedad publica de instancia sin indexar, por reflexion. Declarada como propiedad,
    ''' esta se compararia A SI MISMA: devuelve un <c>String()</c> nuevo en cada llamada, dos arrays
    ''' distintos nunca son iguales, y entonces TODO material difiere de TODO material. Lo detecta el gate
    ''' <c>castshadows-editor</c>.
    ''' <para>REGLA GENERAL PARA ESTA CLASE: agregar una propiedad publica la mete automaticamente en
    ''' la comparacion de materiales. Si lo que se agrega no es un dato del material, tiene que ser una
    ''' Function, un campo, o entrar en la lista de exclusion.</para></para>
    Public Function CamposSoloDelNif() As String()
        If Underlying_Material IsNot Nothing AndAlso Underlying_Material.GetType() Is GetType(BGEM) Then
            Return NifShaderOnlyPropertyNames.Concat({NameOf(CastShadows)}).ToArray()
        End If
        Return NifShaderOnlyPropertyNames
    End Function

    Public Sub ClearDirty()
        _cleanSnapshot = Clone()
    End Sub

    Public Function IsDirty() As Boolean
        If _cleanSnapshot Is Nothing Then Return False
        Return GetDifferences(Me, _cleanSnapshot).Count > 0
    End Function

    ''' <summary>Dirty restringido al estado del ARCHIVO de material (lo que Save_To_Bgsm/Bgem
    ''' persiste): ignora los campos solo-NIF de <see cref="NifShaderOnlyPropertyNames"/>. Es el que
    ''' debe gatear los botones "Save/Save As material" — cambiar el shader type (que va al shader del
    ''' NIF, no al .bgsm) no debe encenderlos.</summary>
    Public Function IsMaterialFileDirty() As Boolean
        If _cleanSnapshot Is Nothing Then Return False
        Return GetDifferences(Me, _cleanSnapshot, CamposSoloDelNif()).Count > 0
    End Function

    ''' <summary>Diagnóstico: la lista COMPLETA de propiedades que difieren del snapshot de carga
    ''' (las que hacen True a <see cref="IsDirty"/>), sin filtrar campos solo-NIF. Sirve para
    ''' instrumentar "por qué se marca modificado" sin adivinar: el call site loguea los nombres.
    ''' Vacía si no hay snapshot (material nunca cargado/limpiado).</summary>
    Public Function GetDirtyDifferences() As List(Of MaterialDifference)
        If _cleanSnapshot Is Nothing Then Return New List(Of MaterialDifference)
        Return GetDifferences(Me, _cleanSnapshot)
    End Function

    ''' <summary>Deep-copy the wrapper by a FIELD-WISE copy of the concrete BGSM/BGEM (NOT a
    ''' binary round-trip). The binary serializer only writes the fields the current Version
    ''' persists, so a round-trip would silently drop every field gated above v2 (Translucency,
    ''' Terrain, Glass, LumEmittance, …) and corrupt the dirty-tracking snapshot with false
    ''' clean/dirty. Reflection copies every public settable property of the material, so the
    ''' snapshot is a true copy regardless of Version. Transient wrapper fields not stored in the
    ''' material (NIF ShaderType, sidecar envmap path, the three alpha-blend fields, skin-tint
    ''' alpha) are copied explicitly.</summary>
    Public Function Clone() As FO4UnifiedMaterial_Class
        Dim copy As New FO4UnifiedMaterial_Class()
        If Underlying_Material IsNot Nothing Then
            Dim t = Underlying_Material.GetType()
            Dim newMat As MaterialLib.BaseMaterialFile = Nothing
            If t Is GetType(BGSM) Then
                newMat = New BGSM()
            ElseIf t Is GetType(BGEM) Then
                newMat = New BGEM()
            End If
            If newMat IsNot Nothing Then
                ' Version is not a [DataMember] (no public setter exclusion needed) but it IS a public
                ' settable property; the reflection loop copies it like any other field.
                For Each p In t.GetProperties(BindingFlags.Public Or BindingFlags.Instance)
                    If Not p.CanRead OrElse Not p.CanWrite Then Continue For
                    If p.GetIndexParameters().Length <> 0 Then Continue For
                    p.SetValue(newMat, p.GetValue(Underlying_Material, Nothing), Nothing)
                Next
                copy.Underlying_Material = newMat
            End If
        End If
        copy._NifShaderType = _NifShaderType
        ' Los dos viajan por la MISMA razón que _NifShaderType: son estado de runtime que no vive en el
        ' payload del .bgsm/.bgem, y los clones que se ESCRIBEN (ShapeMaterialTranscriber,
        ' FaceTextureRepointer) resuelven el tipo efectivo con ellos.
        copy._NifEyeEnvironmentMapping = _NifEyeEnvironmentMapping
        copy._MaterialFileApplied = _MaterialFileApplied
        copy._EnvmapMaskPath = _EnvmapMaskPath
        copy._slot2OfSkyrim = _slot2OfSkyrim
        ' SIN ESTA LINEA UN BGEM CON Cast_Shadows QUEDA `IsDirty` DESDE LA CARGA. `ClearDirty` hace
        ' `_cleanSnapshot = Clone()` y `IsDirty` compara por reflexion TODAS las propiedades publicas — y
        ' `CastShadows` es publica y ya no lleva <BGSMOnly>. Si el clon no copia el respaldo, el original
        ' dice True y el snapshot False: diff permanente, la app pide guardar un material que nadie toco, y
        ' se cae el invariante del que depende Editor_Form ("un dirty implica una mutacion post-carga").
        ' Y peor: los clones que despues se ESCRIBEN (ShapeMaterialTranscriber, FaceTextureRepointer)
        ' apagarian el bit en el NIF de salida, porque Save_To_Shader ahora si lo escribe. La misma linea
        ' que arreglo la lectura convertiria una perdida silenciosa en una escritura destructiva.
        copy._castShadowsDelNif = _castShadowsDelNif
        copy._alphaBlendEnabled = _alphaBlendEnabled
        copy._wetnessAsBaked = _wetnessAsBaked
        copy._blendFunctionSource = _blendFunctionSource
        copy._blendFunctionDest = _blendFunctionDest
        copy._nifAlphaPresent = _nifAlphaPresent
        copy._nifAlphaFlags = _nifAlphaFlags
        copy._nifAlphaThreshold = _nifAlphaThreshold
        copy._materialPayloadApplied = _materialPayloadApplied
        copy._payloadIlegible = _payloadIlegible
        copy._tipoIncorrecto = _tipoIncorrecto
        copy._tipoIncorrectoValor = _tipoIncorrectoValor
        copy._texturasDesbordadas = _texturasDesbordadas
        copy._coloresArchivo = _coloresArchivo?.Copia()
        copy._rutasDelJson = _rutasDelJson
        copy._flotantesDeColor = If(_flotantesDeColor Is Nothing, Nothing, New Dictionary(Of String, MaterialFileReader.RgbDelMotor)(_flotantesDeColor, StringComparer.Ordinal))
        copy._fileBlendRaw = _fileBlendRaw
        copy._nifIsFo4 = _nifIsFo4
        copy._applyArg3 = _applyArg3
        copy._skinTintAlpha = _skinTintAlpha
        copy._NifGlossiness = _NifGlossiness
        copy._NifGlossinessFromShader = _NifGlossinessFromShader
        ' Multiplicador runtime del tint (convención ×2 del pelo SSE): vive en el wrapper, no en el
        ' BGSM, así que el loop de reflexión de arriba no lo alcanza. Sin esto un clon perdería el ×2.
        copy.TintColorScale = TintColorScale
        ' Hecho del record del NPC: vive en el wrapper (NO en el BGSM), así que el loop de reflexión de arriba no
        ' lo alcanza. Sin esto un clon perdería el escritor de alfa de la cara (ResolveEngineAlpha) y el bit F4SPF2
        ' Alpha_Test. Ver NpcDiffuseAlphaTest.
        copy.NpcDiffuseAlphaTest = NpcDiffuseAlphaTest
        ' Hecho de la ley de la cara (compose sin base): mismo caso que NpcDiffuseAlphaTest, vive en el wrapper.
        copy.ComposeDeCaraSinBase = ComposeDeCaraSinBase
        Return copy
    End Function

    ''' <summary>Copia del wrapper para OTRA shape (Split / Clone de WM): <see cref="Clone"/> + el snapshot de
    ''' limpieza clonado, asi el duplicado queda sucio o limpio igual que el original.
    ''' <para>Ley: "una copia por shape, como en la carga" — dos shapes que nombran el mismo .bgsm cargan dos
    ''' objetos. <see cref="Clone"/> NO copia el snapshot a proposito (lo usa <see cref="ClearDirty"/> para FABRICAR
    ''' el snapshot); por eso esto es otra funcion y no un cambio de <see cref="Clone"/>.</para></summary>
    Public Function DuplicarConEstado() As FO4UnifiedMaterial_Class
        Dim copy = Clone()
        copy._cleanSnapshot = If(_cleanSnapshot Is Nothing, Nothing, _cleanSnapshot.Clone())
        Return copy
    End Function

    ''' <summary>El material equivalente en la OTRA familia de shader (BGSM ⇄ BGEM), para la conversion
    ''' Lighting ⇄ Effect de una shape.
    ''' <para>QUE se copia: toda propiedad publica R/W, visible en el grid y sin indice cuya clasificacion
    ''' <see cref="AplicaA"/> sea Both — la misma equivalencia que la clase ya declara para el grid
    ''' (<see cref="Diffuse_or_Base_Texture"/> ↔ Diffuse/BaseTexture, <see cref="GreyscaleTexture"/> ↔
    ''' Greyscale/GrayscaleTexture, <see cref="EnvmapMaskTexture"/> ↔ sidecar/EnvmapMaskTexture...). Lo que no es Both
    ''' queda en el default de <c>MaterialLib</c> (<c>BGSM/BGEM.SetDefaults</c>), que es la fuente del objeto nuevo.</para>
    ''' <para>EXCLUSIONES, todas desde declaraciones de la clase: <see cref="NifShaderOnlyPropertyNames"/> (el tipo
    ''' de shader se deriva abajo), las <c>ReadOnly(True)</c> (Version: la fija el lector del bloque nuevo) y el grupo
    ''' <see cref="AlphaStatePropertyNames"/>, cuyos setters se reclasifican entre si y se transporta entero.</para>
    ''' <para>ALPHA: se siembra del alpha que DIBUJA EL MOTOR (<see cref="ResolveEngineAlpha"/>), no de los campos:
    ''' en FO4 con archivo aplicado el archivo reescribe el NiAlphaProperty (0x1421718BD..19EE) y, al pasar a
    ''' embebido, el bloque inline pasa a ser la ley (<see cref="EngineAlphaLaw"/>).</para>
    ''' <para><paramref name="vocabularioSk"/> = el bloque DESTINO habla el vocabulario de Skyrim (eje del bloque,
    ''' nunca Config_App). En SK no hay cita del motor para derivar el tipo desde los flags (el CK de SSE preserva el
    ''' tipo), asi que EnvironmentMapping y Glowmap NO se copian y el tipo queda Default: perdida declarada. En FO4 el
    ''' tipo es el que el factory 0x14216B610 da sobre los flags del material (<see cref="TipoDelFactory"/>), porque sin
    ''' archivo de material el enum inline del NIF ES el tipo (LoadBinary 0x142178BF0 -> 0x1421CEB20) y asi preview y juego
    ''' coinciden.</para></summary>
    Public Function ConvertidoA(tipoDestino As Type, vocabularioSk As Boolean) As FO4UnifiedMaterial_Class
        If tipoDestino Is Underlying_Material.GetType() Then
            Throw New ArgumentException($"The material is already {tipoDestino.Name}.", NameOf(tipoDestino))
        End If
        Dim conv As New FO4UnifiedMaterial_Class()
        If tipoDestino Is GetType(BGSM) Then
            conv.Underlying_Material = New BGSM()
        ElseIf tipoDestino Is GetType(BGEM) Then
            conv.Underlying_Material = NewBgemNormalized()
        Else
            Throw New ArgumentException($"Unsupported material type {tipoDestino.Name}.", NameOf(tipoDestino))
        End If

        Dim excluidas As New HashSet(Of String)(NifShaderOnlyPropertyNames, StringComparer.Ordinal)
        excluidas.UnionWith(AlphaStatePropertyNames.Values)
        If vocabularioSk Then
            excluidas.Add(NameOf(EnvironmentMapping))
            excluidas.Add(NameOf(Glowmap))
        End If
        For Each p In GetType(FO4UnifiedMaterial_Class).GetProperties(BindingFlags.Public Or BindingFlags.Instance)
            If Not p.CanRead OrElse Not p.CanWrite Then Continue For
            If p.GetIndexParameters().Length <> 0 Then Continue For
            If excluidas.Contains(p.Name) Then Continue For
            Dim br = p.GetCustomAttribute(Of BrowsableAttribute)()
            If br IsNot Nothing AndAlso Not br.Browsable Then Continue For
            Dim ro = p.GetCustomAttribute(Of ReadOnlyAttribute)()
            If ro IsNot Nothing AndAlso ro.IsReadOnly Then Continue For
            If AplicaA(p) <> FieldApplies.Both Then Continue For
            p.SetValue(conv, p.GetValue(Me, Nothing), Nothing)
        Next

        Dim motor = ResolveEngineAlpha()
        conv.RestoreAlphaState(New AlphaStateSnapshot With {
            .Mode = ClassifyTuple(motor.Blend, motor.Src, motor.Dst),
            .Enabled = motor.Blend, .Src = motor.Src, .Dst = motor.Dst,
            .Test = motor.Test, .TestRef = motor.Threshold})

        If tipoDestino Is GetType(BGSM) AndAlso Not vocabularioSk Then
            conv._NifShaderType = conv.TipoDelFactory(conv.EyeEnvironmentMapping)
        End If
        Return conv
    End Function

    ''' <summary>⛔ EL TIPO QUE DA EL FACTORY sobre los flags de ESTE material, con <paramref name="ojo"/> como bit 17: la clase que
    ''' 0x14216B610 (Fallout4.exe 1.11.240; CK 0x142BC6F00) construye sobre los bits que deja el aplicador Fallout4.exe 0x14216AF90 (CK 0x142BC6860),
    ''' que es el Shader Type que el CK escribe al guardar (SaveBinary CK 0x142BD96C0: material-&gt;GetType(), 0x142BD96D5..96FB).
    ''' El bit 17 entra aparte porque el aplicador NO lo escribe (su lista cerrada no lo tiene): sale del bloque del NIF.
    ''' No repite ni la cascada (<see cref="Fo4EngineMaterial.CascadaDelFactory"/>) ni el aplicador
    ''' (<see cref="Fo4GBufferTechnique.MaterialFileTypeBits"/>, la parte del aplicador que alimenta la cascada): los llama. Sin
    ''' asignaciones: el render lo lee varias veces por forma y cuadro. Tools\re-docs\RE_FO4_SHADER_TYPE_CK_SAVE_2026-10-19 §1-§2.</summary>
    Private Function TipoDelFactory(ojo As Boolean) As NiflySharp.Enums.BSLightingShaderType
        Dim f = Fo4GBufferTechnique.MaterialFileTypeBits(If(ojo, 1UL << 17, 0UL), Me)
        Return CType(Fo4EngineMaterial.AppliedFeature(f), NiflySharp.Enums.BSLightingShaderType)
    End Function

    ''' <summary>⛔ DUEÑO UNICO DEL SHADER TYPE (decision del usuario 19-oct): el que lleva el bloque y el que el motor usa.
    ''' <list type="bullet">
    ''' <item>FO4 con archivo .bgsm aplicado (<see cref="ArchivoFo4Aplicado"/>): la cascada del factory sobre los flags del material
    ''' (<see cref="TipoDelFactory"/>). El motor lee el campo del NIF (LoadBinary 0x142178BF0) sólo para elegir la clase con la que
    ''' parsea la cola del bloque y la DESCARTA al aplicar el archivo (SetMaterial 0x142169620 suelta la vieja en 0x1421696B4); el
    ''' CK escribe la clase del factory (RE §1.3, §2.2).</item>
    ''' <item>Bloque de Skyrim, o FO4 sin archivo (sin nombre, o nombre que no resuelve: GetRelatedMaterial va a Create_From_Shader): el
    ''' campo del bloque (<c>_NifShaderType</c>), que es la clase que construye LoadBinary (switch 0x1421CEB20) y la que el CK vuelve a
    ''' escribir cuando no encuentra el archivo (0x142BD57A4 "Could not find material", RE §1.3).</item>
    ''' <item>Archivo nombrado con payload VACIO (Deserialize sale antes de leerlo): el wrapper conserva el material que ya tenia. Uno
    ''' nuevo (GetRelatedMaterial) es BGEM por defecto (<see cref="Underlying_Material"/> = NewBgemNormalized), asi que da Default por la
    ''' rama BGEM del getter (IsBGEM True). Solo un wrapper que YA era BGSM (el editor re-deserializando) cae aca en el campo del
    ''' bloque. Es el comportamiento de antes; esta ola no lo cambia.</item>
    ''' </list>
    ''' <paramref name="transcription"/>: la transcripcion FO4 (bake / export) escribe el bit 17 en 0 (<see cref="OjoDelBloque"/>), y el
    ''' tipo se toma con ese mismo bit.</summary>
    Private Function TipoDelBloque(transcription As Boolean, bloqueSk As Boolean) As NiflySharp.Enums.BSLightingShaderType
#If DEBUG Then
        ' Directed mutants of the gate fo4-shader-type (Fo4GBufferConstants.GateMutantOn, the one switch).
        If Fo4GBufferConstants.GateMutantOn("st-block-ignores-file") Then Return _NifShaderType
        If Fo4GBufferConstants.GateMutantOn("st-block-cascade-without-file") AndAlso Not bloqueSk AndAlso Not ArchivoFo4Aplicado() Then Return TipoDelFactory(EyeEnvironmentMapping)
        If Fo4GBufferConstants.GateMutantOn("st-block-sk-cascade") AndAlso bloqueSk Then Return TipoDelFactory(EyeEnvironmentMapping)
#End If
        If bloqueSk OrElse Not ArchivoFo4Aplicado() Then Return _NifShaderType
        Return TipoDelFactory(OjoDelBloque(transcription, bloqueSk))
    End Function

    ''' <summary>El bit 17 (Eye_Environment_Mapping) que lleva el bloque y que entra a la cascada.
    ''' <list type="bullet">
    ''' <item>Bloque de Skyrim, o FO4 sin archivo aplicado: el del material (<see cref="EyeEnvironmentMapping"/>), que en un bloque recien
    ''' leido es el bit del NIF (Create_From_Shader).</item>
    ''' <item>FO4 con archivo aplicado: el del bloque (<c>_NifEyeEnvironmentMapping</c>). El aplicador no lo escribe (0x14216AF90 / CK
    ''' 0x142BC6860) y el CK guarda los flags del property como quedaron (BSShaderProperty::SaveBinary CK 0x142BC3171..3181), o sea con el
    ''' bit del NIF; el bEnvironmentMappingEye del .bgsm no llega al bloque.</item>
    ''' <item>Transcripcion FO4 (bake / export: corta el nombre del .bgsm): 0. Ley medida del FaceGen del CK, 0 de 14.136 formas con el bit
    ''' (memoria 30-fo4-material-corpus-y-tipo-baked §4); vivia en FaceGenBuilder y se muda aca junto al tipo que la usa.</item>
    ''' </list></summary>
    Private Function OjoDelBloque(transcription As Boolean, bloqueSk As Boolean) As Boolean
#If DEBUG Then
        ' Directed mutants of the gate fo4-shader-type: the .bgsm's bEnvironmentMappingEye decides / the transcription keeps the bit.
        If Fo4GBufferConstants.GateMutantOn("st-eye-from-bgsm") AndAlso Not bloqueSk AndAlso Not transcription AndAlso ArchivoFo4Aplicado() Then Return EyeEnvironmentMapping
        If Fo4GBufferConstants.GateMutantOn("st-transcription-keeps-eye") AndAlso Not bloqueSk AndAlso transcription Then Return If(ArchivoFo4Aplicado(), _NifEyeEnvironmentMapping, EyeEnvironmentMapping)
#End If
        If bloqueSk Then Return EyeEnvironmentMapping
        If transcription Then Return False
        If ArchivoFo4Aplicado() Then Return _NifEyeEnvironmentMapping
        Return EyeEnvironmentMapping
    End Function

    ''' <summary>The Shader Type <see cref="Save_To_Shader"/> writes into <paramref name="shad"/> of <paramref name="Nif"/> (the same
    ''' function, so a caller that decides by it - the FaceGen bake's slot 5 - decides by what is written).</summary>
    Public Function TipoQueSeEscribe(Nif As Nifcontent_Class_Manolo, shad As BSLightingShaderProperty, transcription As Boolean) As NiflySharp.Enums.BSLightingShaderType
        FijarJuegoDelDestino(shad, Nif)
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("st-tipowritten-block") Then Return _NifShaderType
#End If
        Return TipoDelBloque(transcription, IsSkShader(shad))
    End Function

    ''' <summary>Un cambio de una entrada de la cascada: su nombre para la UI, el bit y el valor antes / despues.</summary>
    Public Structure CambioDeEntradaDeTipo
        Public Nombre As String
        Public Bitn As Integer
        Public Antes As Boolean
        Public Despues As Boolean
    End Structure

    ''' <summary>(d) EL PLAN, unica sede del "que flags cambian": con archivo FO4 aplicado el tipo no se guarda, se elige cambiando las
    ''' entradas de la cascada, lo minimo para que <see cref="TipoDelFactory"/> de <paramref name="t"/>: la entrada de ese tipo prendida y
    ''' las de MAYOR prioridad apagadas (las de menor prioridad no cambian la clase: first match, 0x14216B649..0x14216B84B). Default =
    ''' todas apagadas. Devuelve solo las entradas cuyo valor cambia. Un tipo que la cascada no puede dar con un archivo se rechaza
    ''' (<see cref="TiposConArchivo"/>).</summary>
    Private Function PlanParaElTipo(t As NiflySharp.Enums.BSLightingShaderType) As List(Of CambioDeEntradaDeTipo)
#If DEBUG Then
        If Not Fo4GBufferConstants.GateMutantOn("st-plan-accept-any") Then
#End If
        If Not TiposConArchivo().Contains(t) Then
            Throw New ArgumentException($"With a Fallout 4 material file the shader type is the result of the material's flags, and no combination of them gives {t}.")
        End If
#If DEBUG Then
        End If
#End If
        Dim plan As New List(Of CambioDeEntradaDeTipo)
        For Each c In Fo4EngineMaterial.CascadaDelFactory
            Dim e As EntradaDeLaCascada = Nothing
            If Not EntradasDeLaCascada.TryGetValue(c.Bitn, e) Then Continue For
            Dim destino = (c.Feature = CInt(t))
            Dim actual = e.Leer(Me)
#If DEBUG Then
            ' Directed mutants of the gate fo4-shader-type: the plan keeps the higher-priority entries on / lists the unchanged ones /
            ' also turns off the lower-priority ones.
            If Fo4GBufferConstants.GateMutantOn("st-plan-keeps-higher") AndAlso actual AndAlso Not destino Then Continue For
            If Fo4GBufferConstants.GateMutantOn("st-plan-lists-unchanged") AndAlso actual = destino Then plan.Add(New CambioDeEntradaDeTipo With {.Nombre = e.Nombre, .Bitn = c.Bitn, .Antes = actual, .Despues = destino})
            If Fo4GBufferConstants.GateMutantOn("st-plan-lower-off") AndAlso destino Then
                If actual <> destino Then plan.Add(New CambioDeEntradaDeTipo With {.Nombre = e.Nombre, .Bitn = c.Bitn, .Antes = actual, .Despues = destino})
                Dim pasado = False
                For Each c2 In Fo4EngineMaterial.CascadaDelFactory
                    If c2.Bitn = c.Bitn Then pasado = True : Continue For
                    Dim e2 As EntradaDeLaCascada = Nothing
                    If pasado AndAlso EntradasDeLaCascada.TryGetValue(c2.Bitn, e2) AndAlso e2.Leer(Me) Then plan.Add(New CambioDeEntradaDeTipo With {.Nombre = e2.Nombre, .Bitn = c2.Bitn, .Antes = True, .Despues = False})
                Next
                Exit For
            End If
#End If
            If actual <> destino Then plan.Add(New CambioDeEntradaDeTipo With {.Nombre = e.Nombre, .Bitn = c.Bitn, .Antes = actual, .Despues = destino})
            If destino Then Exit For
        Next
        Return plan
    End Function

    ''' <summary>Aplica el plan de <see cref="PlanParaElTipo"/> y lo guarda para que el editor lo muestre y, si el usuario no lo
    ''' confirma, lo deshaga exacto (<see cref="DeshacerUltimoAjusteDeTipo"/>).</summary>
    Private Sub AjustarFlagsAlTipo(t As NiflySharp.Enums.BSLightingShaderType)
        Dim plan = PlanParaElTipo(t)
        For Each c In plan : EntradasDeLaCascada(c.Bitn).Poner(Me, c.Despues) : Next
        _ultimoAjusteDeTipo = plan
        Debug.Assert(TipoDelFactory(_NifEyeEnvironmentMapping) = t, "AjustarFlagsAlTipo: the cascade does not give the chosen type")
    End Sub

    ''' <summary>Estado de la UI, no del material (no se clona ni se compara): el ultimo plan que aplico el setter de
    ''' <see cref="NifShaderType"/> con archivo FO4.</summary>
    Private _ultimoAjusteDeTipo As List(Of CambioDeEntradaDeTipo) = Nothing

    ''' <summary>Los flags que movio el ultimo cambio de tipo con archivo FO4 (vacio si no movio ninguno o no hubo).</summary>
    Public Function UltimoAjusteDeTipo() As IReadOnlyList(Of CambioDeEntradaDeTipo)
        Return If(_ultimoAjusteDeTipo, New List(Of CambioDeEntradaDeTipo))
    End Function

    ''' <summary>Vuelve cada flag del ultimo ajuste a su valor anterior (el "No" del editor): el material queda exactamente como estaba.</summary>
    Public Sub DeshacerUltimoAjusteDeTipo()
        If _ultimoAjusteDeTipo Is Nothing Then Return
        For Each c In _ultimoAjusteDeTipo
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("st-undo-partial") AndAlso c.Bitn = 17 Then Continue For
            If Fo4GBufferConstants.GateMutantOn("st-undo-forgets") Then Continue For
#End If
            EntradasDeLaCascada(c.Bitn).Poner(Me, c.Antes)
        Next
        _ultimoAjusteDeTipo = Nothing
    End Sub

    ''' <summary>Una entrada de la cascada que un archivo FO4 puede mover: su nombre en la UI y como se lee / escribe.</summary>
    Private Structure EntradaDeLaCascada
        Public Nombre As String
        Public Leer As Func(Of FO4UnifiedMaterial_Class, Boolean)
        Public Poner As Action(Of FO4UnifiedMaterial_Class, Boolean)
    End Structure

    ''' <summary>Las entradas de la cascada que un archivo FO4 puede mover, por bit: las cinco que el aplicador copia de bytes del .bgsm
    ''' (bit 7 &lt;- +0x17A, 38 &lt;- +0xA1, 10 &lt;- +0x96, 21 &lt;- +0x97, 18 &lt;- +0x98: 0x14216B085..0x14216B2D0, la tabla
    ''' Fo4GBufferTechnique.MaterialFileTypeBits) y el bit 17 del bloque. El 56 no tiene entrada: su byte +0x14A ningun .bgsm lo pone
    ''' (<see cref="Fo4GBufferTechnique.MultiLayerByteOfAFile"/>).</summary>
    Private Shared ReadOnly EntradasDeLaCascada As New Dictionary(Of Integer, EntradaDeLaCascada) From {
        {17, New EntradaDeLaCascada With {.Nombre = "Eye environment mapping (NIF flag)", .Leer = Function(m) m._NifEyeEnvironmentMapping, .Poner = Sub(m, v) m._NifEyeEnvironmentMapping = v}},
        {7, New EntradaDeLaCascada With {.Nombre = "Environment mapping", .Leer = Function(m) m.EnvironmentMapping, .Poner = Sub(m, v) m.EnvironmentMapping = v}},
        {38, New EntradaDeLaCascada With {.Nombre = "Glow map", .Leer = Function(m) m.Glowmap, .Poner = Sub(m, v) m.Glowmap = v}},
        {10, New EntradaDeLaCascada With {.Nombre = "Face", .Leer = Function(m) m.Facegen, .Poner = Sub(m, v) m.Facegen = v}},
        {21, New EntradaDeLaCascada With {.Nombre = "Skin tint", .Leer = Function(m) m.SkinTint, .Poner = Sub(m, v) m.SkinTint = v}},
        {18, New EntradaDeLaCascada With {.Nombre = "Hair", .Leer = Function(m) m.Hair, .Poner = Sub(m, v) m.Hair = v}}}

    ''' <summary>Los Shader Types que la cascada puede dar con un archivo FO4 aplicado: Default y las clases de
    ''' <see cref="Fo4EngineMaterial.CascadaDelFactory"/> con entrada movible (<see cref="EntradasDeLaCascada"/>). La lista del
    ''' selector de tipo (ShaderTypeConverter) y la validacion del setter.</summary>
    Friend Shared Function TiposConArchivo() As NiflySharp.Enums.BSLightingShaderType()
        Dim l As New List(Of NiflySharp.Enums.BSLightingShaderType) From {NiflySharp.Enums.BSLightingShaderType.Default}
        For Each c In Fo4EngineMaterial.CascadaDelFactory
            If EntradasDeLaCascada.ContainsKey(c.Bitn) Then l.Add(CType(c.Feature, NiflySharp.Enums.BSLightingShaderType))
        Next
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("st-tiposconarchivo-ml") Then l.Add(NiflySharp.Enums.BSLightingShaderType.MultiLayerParallax)
#End If
        Return l.ToArray()
    End Function

    ''' <summary>Los Shader Types que construye el switch de Skyrim SE (SkyrimSE.exe instalado, sha 846efccf...; BSLightingShaderProperty
    ''' vtable RTTI 0x141B3E868, LoadBinary slot 24 0x141518860: lee el campo, 0x14151886D..0x1415188A3, y llama al switch 0x141524370,
    ''' 0x1415188A7). Tabla 0x14152485C, 0x14 casos: 0-11, 14 (Snow, como el 10), 16 (Eye), 18 (como el 9) y 19 (como el 8) construyen
    ''' una clase; 12, 13, 15, 17 y todo valor &gt; 0x13 caen en 0x141524848 (xor eax, eax: ningun material) y LoadBinary lo desreferencia
    ''' igual (0x14151894E mov rax, [r14]): el juego no puede cargar ese bloque. S6 F3.3c: derivada de la tabla unica de la fabrica,
    ''' SseLightingConstants.FactoryClass (los tipos 0..0x13 con clase; los mismos 16 valores).</summary>
    Private Shared ReadOnly TiposQueConstruyeSkyrimSE As NiflySharp.Enums.BSLightingShaderType() =
        Enumerable.Range(0, &H14).Where(Function(t) SseLightingConstants.FactoryClass(CUInt(t)).HasValue).
        Select(Function(v) CType(CUInt(v), NiflySharp.Enums.BSLightingShaderType)).ToArray()

    ''' <summary>S6 P-I3-1: el mismo dueño en forma escalar - ¿la fábrica del juego construye una clase para <paramref name="shaderType"/>?
    ''' Skyrim SE <see cref="SseLightingConstants.FactoryClass"/> (0x141524370), Fallout 4 <see cref="Fo4EngineMaterial.InlineFeature"/>
    ''' (0x1421CEB20): las dos leyes de las que se derivan los arreglos de <see cref="TiposQueConstruyeElJuego"/>. Lo lee el corte de
    ''' NifSceneVisibility.Evaluate (una vez por forma y evaluación: sin arreglos).</summary>
    Friend Shared Function ElJuegoConstruyeElTipo(shaderType As UInteger, skyrim As Boolean) As Boolean
        If skyrim Then Return SseLightingConstants.FactoryClass(shaderType).HasValue
        Return shaderType <= CUInt(Integer.MaxValue) AndAlso Fo4EngineMaterial.InlineFeature(CInt(shaderType)) >= 0
    End Function

    ''' <summary>⛔ DUEÑO UNICO de "tipos validos por juego": los Shader Types para los que el LoadBinary del juego del bloque construye una
    ''' clase de material. Fallout 4 = los que <see cref="Fo4EngineMaterial.InlineFeature"/> (el switch 0x1421CEB20, tabla 0x1421CEE7C)
    ''' resuelve a una clase; fuera de la tabla 0x1421CEE71 devuelve ningun material (xor eax, eax) y LoadBinary lo desreferencia
    ''' (0x142178CD6 mov rax, [r14]). Skyrim SE = <see cref="TiposQueConstruyeSkyrimSE"/>. (Medido: los dos switches construyen el mismo
    ''' conjunto de valores; Dismemberment 20 no lo construye ninguno.)</summary>
    Friend Shared Function TiposQueConstruyeElJuego(skyrim As Boolean) As NiflySharp.Enums.BSLightingShaderType()
#If DEBUG Then
        ' Directed mutants of the gate fo4-shader-type: one case of a game's switch added / dropped.
        If Fo4GBufferConstants.GateMutantOn("st-games-sse-drop14") AndAlso skyrim Then Return TiposQueConstruyeSkyrimSE.Where(Function(t) CUInt(t) <> 14UI).ToArray()
        If Fo4GBufferConstants.GateMutantOn("st-games-sse-add12") AndAlso skyrim Then Return TiposQueConstruyeSkyrimSE.Concat({CType(12UI, NiflySharp.Enums.BSLightingShaderType)}).ToArray()
        If Fo4GBufferConstants.GateMutantOn("st-games-fo4-add20") AndAlso Not skyrim Then
            Return [Enum].GetValues(Of NiflySharp.Enums.BSLightingShaderType)().Where(Function(t) Fo4EngineMaterial.InlineFeature(CInt(t)) >= 0 OrElse CUInt(t) = 20UI).ToArray()
        End If
        If Fo4GBufferConstants.GateMutantOn("st-games-fo4-drop19") AndAlso Not skyrim Then
            Return [Enum].GetValues(Of NiflySharp.Enums.BSLightingShaderType)().Where(Function(t) Fo4EngineMaterial.InlineFeature(CInt(t)) >= 0 AndAlso CUInt(t) <> 19UI).ToArray()
        End If
#End If
        If skyrim Then Return TiposQueConstruyeSkyrimSE
        Return [Enum].GetValues(Of NiflySharp.Enums.BSLightingShaderType)().
            Where(Function(t) ElJuegoConstruyeElTipo(CUInt(t), False)).ToArray()
    End Function

    ''' <summary>¿El juego de esta forma construye su Shader Type? Con archivo FO4 aplicado siempre (la cascada solo da clases); sin
    ''' archivo, el campo del bloque contra <see cref="TiposQueConstruyeElJuego"/>. False = el NIF trae un tipo que su juego no carga: el
    ''' editor lo muestra igual (no se pierde) con un aviso.</summary>
    Public Function TipoLoConstruyeSuJuego() As Boolean
        If Not IsBGSM() OrElse ArchivoFo4Aplicado() Then Return True
        Return TiposQueConstruyeElJuego(skyrim:=Not _nifIsFo4).Contains(_NifShaderType)
    End Function

    ''' <summary>La lista del selector de tipo: con archivo FO4 aplicado, <see cref="TiposConArchivo"/>; si no, los que construye el juego
    ''' del bloque (<see cref="TiposQueConstruyeElJuego"/>), mas el tipo actual si el NIF trae uno que su juego no construye, para que se
    ''' vea y no se pierda.</summary>
    Friend Function TiposDelSelector() As NiflySharp.Enums.BSLightingShaderType()
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("st-selector-all") Then Return [Enum].GetValues(Of NiflySharp.Enums.BSLightingShaderType)()
#End If
        If ArchivoFo4Aplicado() Then Return TiposConArchivo()
        Dim l = TiposQueConstruyeElJuego(skyrim:=Not _nifIsFo4).ToList()
        If Not l.Contains(_NifShaderType) Then l.Add(_NifShaderType)
        Return l.ToArray()
    End Function

    ''' <summary>The Shader Type field of the NIF block as LoadBinary reads it (0x142178C12..C26). With a FO4 material file applied it is
    ''' only the file-less fallback (<see cref="TipoDelBloque"/>).</summary>
    Private _NifShaderType As NiflySharp.Enums.BSLightingShaderType = NiflySharp.Enums.BSLightingShaderType.Default

    ''' <summary>SLSF1 bit 17 (Eye_Environment_Mapping) TAL COMO VIENE DEL NIF, guardado aparte del
    ''' material porque el motor NUNCA lo pisa desde el archivo de material.
    ''' <para>SYNC: <c>Tools\re-docs\RE_FO4_SHADER_TYPE_CK_SAVE_2026-10-19</c> §2.2, RE de <c>Fallout4.exe</c> 1.11.240 —
    ''' el aplicador 0x14216AF90 (CK 0x142BC6860) hace overwrite incondicional de los bits
    ''' 7/10/18/21/38/56 desde los bytes del material, pero **no escribe el bit 17** (lista cerrada de su <c>edx</c>):
    ''' Eye sobrevive del NIF inline (SLSF1 bit 17). Es el único tipo que el material no controla por flag.
    ''' Por eso `EyeEnvironmentMapping` (que sale del BGSM) NO es la fuente del motor cuando hay
    ''' archivo de material, y este campo sí.</para></summary>
    Private _NifEyeEnvironmentMapping As Boolean = False

    ''' <summary>True cuando sobre este material se aplicó un ARCHIVO de material (.bgsm/.bgem).
    ''' <para>Es el disparador del motor, no una preferencia: el aplicador por geometria 0x1421769E0 / 0x142171420 (Fallout4.exe
    ''' 1.11.240) saca el nombre del property, carga el archivo (0x1417A9D80) y, si carga, ApplyMaterialData 0x1421715E0 corre el merge
    ''' 0x14216AF90 y el factory 0x14216B610. Sin nombre, o si no carga, ninguno de los dos corre y el enum inline del NIF ES el tipo
    ''' (RE_FO4_SHADER_TYPE_CK_SAVE_2026-10-19 §2.2). Se sella en <see cref="Deserialize"/>, que es la única puerta por
    ''' la que entra un payload de material (GetRelatedMaterial llama ahí).</para></summary>
    Private _MaterialFileApplied As Boolean = False
    ' Env mask path for BGSM — NIF texture set slot 5. Not serialized in the .bgsm binary
    ' (BGSM has no envmapMaskTexture field; path lives only in the NIF texture set).
    ' Evidence: BodySlide MaterialFile.cpp:91-113 (BGSM binary has 9 strings, none for envmask),
    ' OutfitProject.cpp:2436-2450 (BodySlide never assigns texFiles[5] from BGSM;
    ' solo la rama BGEM lo hace, :2449). Re-anclado 2026-08-29: el bloque se mudo desde
    ' PreviewWindow.cpp, que upstream refactorizo de ~450 a 99 lineas.
    ' Roundtrip across .bgsm Save/Load is preserved via a sidecar `.bgsm.json` written next
    ' to the .bgsm — see Save_To_Bgsm and Deserialize(Diccionario,...).
    Private _EnvmapMaskPath As String = ""
    ''' <summary>The material is a Skyrim shader's (read from one, or a file applied to one): GlowTexture and LightingTexture name ONE slot of its texture set, the 2.</summary>
    Private _slot2OfSkyrim As Boolean = False
    Private Shared ReadOnly GrayscaleTextureWidthCache As New ConcurrentDictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)

    ' Requisito C: MaskWrites es visible en el grid pero deshabilitado en v2 (gate v>=6, no persistible en
    ' FO4 v2; lo aplica FieldGates).
    <Category("Rendering")>
    Public Property MaskWrites As MaskWriteFlags
        Get
            Return Underlying_Material.MaskWrites
        End Get
        Set(value As MaskWriteFlags)
            Underlying_Material.MaskWrites = value
        End Set
    End Property

    <Category("(Type)")>
    Public ReadOnly Property MaterialType As Type
        Get
            Return Underlying_Material.GetType
        End Get
    End Property

    <Category("(Type)")>
    <DefaultValue(NiflySharp.Enums.BSLightingShaderType.Default)>
    <TypeConverter(GetType(ShaderTypeConverter))>
    Public Property NifShaderType As NiflySharp.Enums.BSLightingShaderType
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return TipoDelBloque(transcription:=False, bloqueSk:=False)
                Case GetType(BGEM)
                    Return NiflySharp.Enums.BSLightingShaderType.Default
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As NiflySharp.Enums.BSLightingShaderType)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' Con archivo FO4 aplicado el tipo ES la cascada de los flags: elegirlo mueve los flags (decision 19-oct (d)).
                    ' Sin archivo (o Skyrim) es el campo del bloque y se edita solo, como siempre.
#If DEBUG Then
                    If Fo4GBufferConstants.GateMutantOn("st-setter-ignores") Then Exit Select
#End If
                    If ArchivoFo4Aplicado() Then
                        AjustarFlagsAlTipo(value)
                    Else
                        _NifShaderType = value
                    End If
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    ' Skin tint strength → shader SkinTintAlpha (FO4 shaderType=5 SkinTint). NOT a BGSM field:
    ' the BGSM carries no skin-tint-alpha; it is an NPC-level value (QNAM TextureLighting's A /
    ' the SkinTone tint-layer opacity) that the engine/CK bakes inline. Transient runtime field,
    ' like NifShaderType: read from the shader in Create_From_Shader, written back in
    ' Save_To_Shader (gated on SkinTint), never serialized to the .bgsm (disk round-trip unaffected).
    ' The app sets it from the NPC's TextureLightingFloats.A before baking — same split as the skin
    ' tone COLOR (app resolves it into HairTintColor, the library writes it). Defaults to 1.0 (full)
    ' for materials with no NPC context (render / WM editing).
    Private _skinTintAlpha As Single = 1.0F
    <Category("Coloring")>
    <BGSMOnly()>
    Public Property SkinTintAlpha As Single
        Get
            Return _skinTintAlpha
        End Get
        Set(value As Single)
            _skinTintAlpha = value
        End Set
    End Property

    ' Glossiness CRUDA del shader SSE (shad.Glossiness, exponente ~2..2048). NO es campo BGSM:
    ' el BGSM guarda la Smoothness normalizada (0..1). Se transporta para que el shader SSE use
    ' el exponente crudo directo (pow(NdotH, glossiness)) en vez de reconstruirlo con exp2 desde
    ' Smoothness. Solo se usa en el path SSE; en FO4 el shader deriva de Smoothness.
    ' pre-S7 (7-dic): esta nota decia «Friend para que GetDifferences/AreEqualWithTrace no lo dupliquen con Smoothness», pero es
    ' Public desde el 9-jul («SSE BETA») y el comparador del archivo lo miraba: con el material de prueba reusado de WM
    ' (Revisa_Material) daba el falso «Must save materials modification». Queda Public (la grilla de propiedades de WM la muestra, de
    ' solo lectura; lectores fuera de la clase, censo del 7-dic: ControllerRest.vb:1179 y Render.vb de la biblioteca y
    ' Tools\ShadowGate\Fo4CostBench.vb:191) y sale de la comparacion CONTRA EL ARCHIVO por el mecanismo que ya existe: esta en
    ' NifShaderOnlyPropertyNames (CamposSoloDelNif -> AreEqualToMaterialFile / IsMaterialFileDirty), como NifShaderType.
    Private _NifGlossiness As Single = 1.0F
    Public ReadOnly Property NifGlossiness As Single
        Get
            Return _NifGlossiness
        End Get
    End Property

    ''' <summary>True sólo si <see cref="_NifGlossiness"/> se leyó de un shader REAL (no es el default 1.0).
    ''' Sin esto, un material venido de un `.bgsm` suelto escribiría 1.0 como glossiness.</summary>
    Private _NifGlossinessFromShader As Boolean = False

    ''' <summary>La conversión Glossiness↔Smoothness NO es reversible, pero NO acumula.
    ''' `SseGlossinessToSmoothness` (log2) y `SmoothnessToSseGlossiness` (pow) pasan por un Single de
    ''' 24 bits de mantisa, y el exponente necesita más: MEDIDO sobre 3014 valores de glossiness reales,
    ''' 2322 no vuelven al valor original — p.ej. **30.0 → 29,999996185302734** (`00 00 f0 41` →
    ''' `fe ff ef 41`), y **80.0 → 80,00000762939453**: el error va para los DOS lados, no siempre baja.
    ''' MEDIDO también que el segundo guardado ya no mueve el valor (30 → 29,999996 → 29,999996 → …): es una
    ''' cuantización de UNA sola vez, no una deriva que empeora con el uso.
    ''' <para>El arreglo NO es redondear: medido, hacen falta 9 decimales para volver exacto, y un Single
    ''' no los sostiene (~7 dígitos). El arreglo es **no reconvertir lo que el usuario no tocó**: si
    ''' `Smoothness` no divergió del snapshot de carga, se reescribe el glossiness CRUDO del NIF.
    ''' Alcance: sólo el round-trip NIF SSE → material en memoria → NIF SSE. Un `.bgsm` en disco guarda
    ''' `Smoothness` nativo y nunca pasa por esta conversión.</para>
    ''' <para>NO cambiar `BGSM.Smoothness` a Double para arreglar esto: el campo vive en MaterialLib y su
    ''' formato binario lo persiste como Single (ver `BGSM.Deserialize`/`Serialize`) — ensancharlo obliga
    ''' a tocar la librería de materiales y no compra nada que esto no dé ya.</para></summary>
    ''' <remarks>NO usar el seguimiento de cambios (`_cleanSnapshot`/`IsDirty`) para esto: eso
    ''' responde "¿divergió del estado de carga?", que depende de que el snapshot exista y de por qué
    ''' camino se editó. Acá la pregunta es más simple y no tiene estado oculto: **¿el crudo guardado
    ''' sigue proyectando EXACTAMENTE a la Smoothness actual?** Si sí, nadie lo tocó y el crudo es el
    ''' valor bueno. Si no, hubo una edición y hay que convertir. Función pura del estado actual.</remarks>
    Private Function NifGlossinessStillMatchesSmoothness() As Boolean
        If Not _NifGlossinessFromShader Then Return False
        If Not (TypeOf Underlying_Material Is BGSM) Then Return False
        Return SseGlossinessToSmoothness(_NifGlossiness) = Me.Smoothness
    End Function

    ' Modelo del estado de alpha-blend: los cuatro valores canonicos (None/Standard/Additive/Multiplicative)
    ' fijan cada uno una tupla (enabled, src, dst). Unknown es la valvula de escape para combinaciones que no
    ' matchean ninguno: ahi los tres campos de abajo son el estado autoritativo y vienen del NiAlphaProperty
    ' del NIF, no del BGSM (cuyo serializador hardcodea (0,6,7) para Unknown y no puede llevar tuplas
    ' arbitrarias). Los setters de los tres campos re-clasifican la tupla contra los 5 patrones y promueven o
    ' degradan el enum; el setter del enum deriva los tres campos cuando el valor es canonico y los deja en paz
    ' cuando es Unknown. Los renderers consumen NiAlphaProperty.Flags del NIF, asi que la persistencia en el NIF
    ' es la fuente de verdad.
    Private _alphaBlendEnabled As Boolean = False
    Private _blendFunctionSource As NiflySharp.Enums.AlphaFunction = NiflySharp.Enums.AlphaFunction.SRC_ALPHA
    Private _blendFunctionDest As NiflySharp.Enums.AlphaFunction = NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA
    Private _suppressAutoPromotion As Boolean = False

    ' ESTADO QUE NECESITA LA LEY DEL MOTOR para resolver el alfa (ResolveEngineAlpha). Son CAMPOS PRIVADOS y no
    ' propiedades a proposito: GetDifferences/IsDirty comparan por reflexion TODAS las propiedades publicas, y esto
    ' es procedencia de la carga, no un valor editable. Clone los copia.
    '   _nifAlpha*            = el NiAlphaProperty del NIF tal como vino (flags crudos y umbral), antes de que el
    '                           material lo pise: el motor lo conserva intacto cuando el BGSM no pide ni blend ni test.
    '   _materialPayloadApplied = el payload del .bgsm/.bgem (binario o JSON) se deserializo de verdad (no vacio).
    '   _nifIsFo4             = el NIF es de FO4 (en SSE no hay archivo de material: manda el NIF).
    '   _applyArg3            = tercer argumento de ApplyMaterialData con el que el motor aplica ESTE material:
    '                           True en material swap (0x140256672) y en los overlays de F4EE; False en la carga normal.
    Private _nifAlphaPresent As Boolean = False
    ''' <summary>The shape's NIF carried a NiAlphaProperty (read where the alpha state is seeded from the NIF). SSE's
    ''' pass law tells "no NiAlphaProperty" apart from "one with blend and test off" (SseRenderPassLaw).</summary>
    Friend ReadOnly Property NifAlphaPropertyPresent As Boolean
        Get
            Return _nifAlphaPresent
        End Get
    End Property
    Private _nifAlphaFlags As UShort = 0
    Private _nifAlphaThreshold As Byte = 0
    Private _materialPayloadApplied As Boolean = False
    ''' <summary>Ola 7h round 4e (re27 1): why MaterialLib could not read the applied file, read then as the engine reads it
    ''' (MaterialFileReader.LecturaMaterial.Ilegible); Nothing for a full read.</summary>
    Private _payloadIlegible As String = Nothing
    ''' <summary>Ola 7h round 4e (re28 1): the JSON key whose type makes the game abort (MaterialFileReader.LecturaMaterial.TipoIncorrecto).</summary>
    Private _tipoIncorrecto As String = Nothing
    ''' <summary>The file's blend pair when MaterialLib cannot represent it (MaterialFileReader); applies while the mode
    ''' stays Unknown.</summary>
    Private _fileBlendRaw As MaterialFileReader.BlendCrudoArchivo
    ''' <summary>Ola JSON (27-oct-2026): what the abort key held (MaterialFileReader.LecturaMaterial.TipoIncorrectoValor).</summary>
    Private _tipoIncorrectoValor As String = Nothing
    ''' <summary>Ola JSON: the JSON texture paths that overflow the engine's 271-byte buffer (LecturaMaterial.TexturasDesbordadas).</summary>
    Private _texturasDesbordadas As IReadOnlyList(Of String) = Nothing
    ''' <summary>Ola JSON: the applied file's colours as the engine holds them, three floats each (MaterialFileReader.ColoresDelMotor);
    ''' assigning a colour drops its float (SoltarColorDelArchivo). Nothing = no material file applied.</summary>
    Private _coloresArchivo As MaterialFileReader.ColoresDelMotor = Nothing
    ''' <summary>Ola JSON: the applied file's floats of each of MaterialLib's colour fields, by property name
    ''' (MaterialFileReader.LecturaMaterial.FlotantesDeColor): what a save writes back, whatever the version; assigning a colour drops
    ''' its entry (SoltarColorDelArchivo / SoltarFlotanteDeColor). Nothing = no material file applied.</summary>
    Private _flotantesDeColor As Dictionary(Of String, MaterialFileReader.RgbDelMotor) = Nothing
    ''' <summary>Ola JSON (user decision 27-oct-2026): the applied file was a JSON (LecturaMaterial.EsJson): a save writes its texture paths
    ''' with '\' (MaterialFileReader.Escribir).</summary>
    Private _rutasDelJson As Boolean = False
    Private _nifIsFo4 As Boolean = False
    Private _applyArg3 As Boolean = False

    <Category("Opacity")>
    <DefaultValue(AlphaBlendModeType.Unknown)>
    Public Property AlphaBlendMode As MaterialLib.BaseMaterialFile.AlphaBlendModeType
        Get
            Return Underlying_Material.AlphaBlendMode
        End Get
        Set(value As MaterialLib.BaseMaterialFile.AlphaBlendModeType)
            Underlying_Material.AlphaBlendMode = value
            If value <> AlphaBlendModeType.Unknown Then
                Dim t = CanonicalTuple(value)
                _suppressAutoPromotion = True
                Try
                    _alphaBlendEnabled = t.Enabled
                    _blendFunctionSource = t.Src
                    _blendFunctionDest = t.Dst
                Finally
                    _suppressAutoPromotion = False
                End Try
            End If
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(False)>
    Public Property AlphaBlendEnabled As Boolean
        Get
            Return _alphaBlendEnabled
        End Get
        Set(value As Boolean)
            _alphaBlendEnabled = value
            If Not _suppressAutoPromotion Then RecomputeAlphaBlendModeFromFields()
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(NiflySharp.Enums.AlphaFunction.SRC_ALPHA)>
    Public Property BlendFunctionSource As NiflySharp.Enums.AlphaFunction
        Get
            Return _blendFunctionSource
        End Get
        Set(value As NiflySharp.Enums.AlphaFunction)
            _blendFunctionSource = value
            If Not _suppressAutoPromotion Then RecomputeAlphaBlendModeFromFields()
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA)>
    Public Property BlendFunctionDest As NiflySharp.Enums.AlphaFunction
        Get
            Return _blendFunctionDest
        End Get
        Set(value As NiflySharp.Enums.AlphaFunction)
            _blendFunctionDest = value
            If Not _suppressAutoPromotion Then RecomputeAlphaBlendModeFromFields()
        End Set
    End Property

    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property NormalTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).NormalTexture
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).NormalTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).NormalTexture = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).NormalTexture = value
            End Select
        End Set
    End Property
    Public Function IsBGEM() As Boolean
        Select Case Underlying_Material.GetType
            Case GetType(BGEM)
                Return True
            Case Else
                Return False
        End Select
    End Function
    Public Function IsBGSM() As Boolean
        Select Case Underlying_Material.GetType
            Case GetType(BGSM)
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>La clase de material con la que el motor dibuja la shape (<see cref="ResolveEffectiveType"/>), en el orden de la
    ''' cascada del factory 0x14216B610 (Fallout4.exe 1.11.240): Eye&gt;Envmap&gt;Glowmap&gt;Face&gt;SkinTint&gt;HairTint&gt;
    ''' MultiLayerParallax&gt;Default.</summary>
    Public Enum EffectiveLightingType
        [Default] = 0
        Envmap = 1
        Glowmap = 2
        Face = 3
        SkinTint = 4
        HairTint = 5
        Eye = 6
        MultiLayerParallax = 7
    End Enum

    ''' <summary>La clase de material con la que el motor dibuja esta shape: <see cref="NifShaderType"/> (el duenio) leido como clase.
    ''' Con archivo FO4 es la cascada del factory (Glowmap antes que Hair: un pelo con Glow_Map es material Glowmap y pierde el tint,
    ''' y ESO es lo que hace el motor); sin archivo, la clase del switch de LoadBinary 0x1421CEB20 para el campo del bloque.
    ''' BGEM devuelve Default (su render va por el path bIsEffectShader, no por este tipo). Los tipos que no son clases de
    ''' iluminacion de la cascada (Parallax, Landscape...) dan Default: 0 formas en el corpus FO4
    ''' (Tools\re-docs\CENSO_FO4_SHADER_TYPE_2026-10-19 §1).</summary>
    Public Function ResolveEffectiveType() As EffectiveLightingType
        If IsBGEM() Then Return EffectiveLightingType.[Default]
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("st-ml-unmapped") AndAlso NifShaderType = NiflySharp.Enums.BSLightingShaderType.MultiLayerParallax Then Return EffectiveLightingType.[Default]
#End If
        Select Case NifShaderType
            Case NiflySharp.Enums.BSLightingShaderType.EyeEnvmap : Return EffectiveLightingType.Eye
            Case NiflySharp.Enums.BSLightingShaderType.EnvironmentMap : Return EffectiveLightingType.Envmap
            Case NiflySharp.Enums.BSLightingShaderType.GlowShader : Return EffectiveLightingType.Glowmap
            Case NiflySharp.Enums.BSLightingShaderType.FaceTint : Return EffectiveLightingType.Face
            Case NiflySharp.Enums.BSLightingShaderType.SkinTint : Return EffectiveLightingType.SkinTint
            Case NiflySharp.Enums.BSLightingShaderType.HairTint : Return EffectiveLightingType.HairTint
            Case NiflySharp.Enums.BSLightingShaderType.MultiLayerParallax : Return EffectiveLightingType.MultiLayerParallax
            Case Else : Return EffectiveLightingType.[Default]
        End Select
    End Function

    ''' <summary>¿El motor dibuja esta shape con la clase Eye? Predicado del duenio (<see cref="ResolveEffectiveType"/>).
    ''' <para>Con archivo el bit 17 que entra a la cascada es el del NIF: el aplicador 0x14216AF90 no lo escribe
    ''' (<see cref="OjoDelBloque"/>), así que el bEnvironmentMappingEye del .bgsm no decide.</para>
    ''' <para>MEDIDO sobre el corpus (230.791 entradas .nif de FO4, 1.116.077 shapes con .bgsm
    ''' resoluble): 70 shapes en 62 NIF tienen BGSM eye=1 con el bit 17 del NIF APAGADO — la app las
    ''' ruteaba como Eye y el motor no (54 van a Envmap, 16 a Default). El caso inverso —motor Eye y app
    ''' no— es <b>0 shapes</b>, así que este cambio no puede apagar un Eye legítimo.</para></summary>
    Public Function IsEngineEye() As Boolean
        Return ResolveEffectiveType() = EffectiveLightingType.Eye
    End Function

    ''' <summary>¿El motor dibuja esta shape con la clase Face (FaceTint)? Predicado del duenio (<see cref="ResolveEffectiveType"/>);
    ''' la unica puerta para "es la cara" en las dos apps (NPC Manager: tinte, overlays, TRI de chargen, slot 5 del bake).</summary>
    Public Function IsEngineFace() As Boolean
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("st-face-raw") Then Return _NifShaderType = NiflySharp.Enums.BSLightingShaderType.FaceTint
#End If
        Return ResolveEffectiveType() = EffectiveLightingType.Face
    End Function

    ''' <summary>¿El motor trata esta shape como PIEL? Única puerta para los gates de sustitución de
    ''' textura de piel; nadie compara <see cref="NifShaderType"/> contra SkinTint por su cuenta.
    ''' <para>Predicado del duenio (<see cref="ResolveEffectiveType"/>): con archivo FO4 el aplicador 0x14216AF90 pisa el bit 21
    ''' (Skin_Tint) desde el byte <c>+0x97</c> del ARCHIVO y el factory 0x14216B610 reconstruye la clase desde los flags ya
    ''' merged; el enum inline del NIF se descarta. Sin archivo el enum inline SÍ es el tipo.</para>
    ''' <para>MEDIDO: 20 shapes en 9 NIF de FO4 declaran SkinTint en el NIF y su .bgsm dice
    ''' <c>bSkinTint = false</c> (los nueve de <c>Meshes\imAarwyn\AWNOveralls\</c>): la app les ponía las
    ''' texturas del CUERPO a la ropa. Régimen inline: 95.583 shapes FO4 + 120.431 SSE, 0 discrepancias
    ''' ⇒ esta rama no puede regresionar ahí y SSE no se mueve un bit.</para></summary>
    Public Function IsEngineSkinTint() As Boolean
        Return ResolveEffectiveType() = EffectiveLightingType.SkinTint
    End Function

    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property Diffuse_or_Base_Texture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).DiffuseTexture
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).BaseTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).DiffuseTexture = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).BaseTexture = value
            End Select
        End Set
    End Property

    <Category("Textures")>
    <BGSMOnly()>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property SmoothSpecTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).SmoothSpecTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SmoothSpecTexture = value
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property GreyscaleTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).GreyscaleTexture
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).GrayscaleTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).GreyscaleTexture = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).GrayscaleTexture = value
            End Select
        End Set
    End Property

    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property GlowTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).GlowTexture
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).GlowTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    SetGlowOrLightMask(CType(Underlying_Material, BGSM), value, esElResplandor:=True)
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).GlowTexture = value
            End Select
        End Set
    End Property
    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property EnvmapTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).EnvmapTexture
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).EnvmapTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).EnvmapTexture = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).EnvmapTexture = value
            End Select
        End Set
    End Property

    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property SpecularTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).SpecularTexture
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).SpecularTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SpecularTexture = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).SpecularTexture = value
            End Select
        End Set
    End Property

    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property LightingTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).LightingTexture
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).LightingTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    SetGlowOrLightMask(CType(Underlying_Material, BGSM), value, esElResplandor:=False)
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).LightingTexture = value
            End Select
        End Set
    End Property

    <Category("Textures")>
    <BGSMOnly()>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property FlowTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).FlowTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).FlowTexture = value
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Textures")>
    <BGSMOnly()>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property DisplacementTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).DisplacementTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).DisplacementTexture = value
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Textures")>
    <BGSMOnly()>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property InnerLayerTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).InnerLayerTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).InnerLayerTexture = value
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Textures")>
    <BGSMOnly()>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property WrinklesTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).WrinklesTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).WrinklesTexture = value
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Textures")>
    <BGSMOnly()>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property DistanceFieldAlphaTexture As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).DistanceFieldAlphaTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).DistanceFieldAlphaTexture = value
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Textures")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property EnvmapMaskTexture As String
        Get
            ' BGSM has no native envmapMaskTexture field in its binary.
            ' Path lives runtime in _EnvmapMaskPath (populated from NIF texture set slot 5
            ' on load, or from sidecar `.bgsm.json` when deserializing from disk).
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return If(_EnvmapMaskPath, "")
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).EnvmapMaskTexture
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    _EnvmapMaskPath = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).EnvmapMaskTexture = value
            End Select
        End Set
    End Property

    ' Hidden from the grid: SEMANTIC ALIAS of DisplacementTexture (slot 3, SSE FaceTint detail mask).
    ' Same backing slot -> showing both duplicated it. Kept as code accessor; edit via DisplacementTexture.
    <Browsable(False)>
    <BGSMOnly()>
    Public Property DetailMaskTexture As String
        Get
            ' BGSM: shares slot 3 with DisplacementTexture (FO4=displacement, SSE FaceTint=detail mask)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).DisplacementTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).DisplacementTexture = value
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    ' Hidden from the grid: SEMANTIC ALIAS of LightingTexture (slot 6). Same backing slot -> showing both
    ' duplicated it. The old tint-overlay use was removed; kept as code accessor; edit via LightingTexture.
    <Browsable(False)>
    <BGSMOnly()>
    Public Property TintMaskTexture As String
        Get
            ' BGSM: shares slot 6 with LightingTexture (SSE FaceTint=tint mask)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).LightingTexture
                Case GetType(BGEM)
                    Return ""
            End Select
            Throw New Exception("Unsupported material type")
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    SetGlowOrLightMask(CType(Underlying_Material, BGSM), value, esElResplandor:=False)
                Case GetType(BGEM)
                    ' No operation
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(1.0F)>
    Public Property Alpha As Single
        Get
            Return Underlying_Material.Alpha
        End Get
        Set(value As Single)
            Underlying_Material.Alpha = value
        End Set
    End Property

    <Category("UVs")>
    <DefaultValue(0F)>
    Public Property UOffset As Single
        Get
            Return Underlying_Material.UOffset
        End Get
        Set(value As Single)
            Underlying_Material.UOffset = value
        End Set
    End Property

    <Category("UVs")>
    <DefaultValue(0F)>
    Public Property VOffset As Single
        Get
            Return Underlying_Material.VOffset
        End Get
        Set(value As Single)
            Underlying_Material.VOffset = value
        End Set
    End Property

    <Category("UVs")>
    <DefaultValue(1.0F)>
    Public Property UScale As Single
        Get
            Return Underlying_Material.UScale
        End Get
        Set(value As Single)
            Underlying_Material.UScale = value
        End Set
    End Property

    <Category("UVs")>
    <DefaultValue(1.0F)>
    Public Property VScale As Single
        Get
            Return Underlying_Material.VScale
        End Get
        Set(value As Single)
            Underlying_Material.VScale = value
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(False)>
    Public Property AlphaTest As Boolean
        Get
            Return Underlying_Material.AlphaTest
        End Get
        Set(value As Boolean)
            Underlying_Material.AlphaTest = value
        End Set
    End Property

    ''' <summary><b>HECHO del record: esta forma es la del head part de CARA de un NPC con ACBS Diffuse Alpha Test
    ''' (0x01000000).</b> Es la condicion del escritor de alfa de la cabeza del motor (Fallout4.exe 1.11.240,
    ''' 0x1406EEA90): BSLightingShaderProperty (RTTI 0x143E5DCD0, 0x1406EEB93..BA6) + head part tipo 1 Face
    ''' (0x1406EEBB8) + NPC con el bit (test byte [npc+0x73],1 @0x1406EEC0D) => prende SF2 Alpha_Test (0x1406EEC1E) y
    ''' engancha un NiAlphaProperty NUEVO 0x02EC umbral 0 (0x1406EEC23..C7D). La lib lo aplica en
    ''' <see cref="ResolveEngineAlpha"/> (preview y transcripcion) y en el bit SF2 de Save_To_Shader.
    ''' <para>Lo que sigue es la historia de la decision de escritura del bit; vale para el bit SF2.</para>
    ''' <para>La libreria
    ''' es agnostica: no sabe que es un NPC, un head part ni un texture set, solo recibe una decision.</para>
    ''' <para>Existe porque esta MEDIDO que la decision NO es funcion del material: sobre los 1489 NIFs
    ''' horneados por el CK (16.883 shapes) el bit Alpha_Test esta puesto en EXACTAMENTE 1 shape, mientras que
    ''' 10.995 shapes tienen NiAlphaProperty y NO tienen el bit. Un material con <see cref="AlphaTest"/>=True no
    ''' implica el bit, asi que la lib no puede derivarlo.</para>
    ''' <para>Semantica (las dos ramas estan medidas, no hay una tercera inventada): <c>Nothing</c> = sin
    ''' decision externa, la lib deriva del material como siempre (es el default, ningun consumidor cambia de
    ''' comportamiento); <c>False</c> = VETO, si el shape fuente no traia NiAlphaProperty no se le ESTRENA uno
    ''' -el round-trip no se toca- y el bit queda limpio; <c>True</c> = se escribe el bit y se permite fabricar.</para>
    ''' <para>⚠ï¸ NO implementado a proposito: forzar la fabricacion cuando el material NO tiene alpha. El CK si
    ''' lo haria, pero no existe ni un caso (el unico consumidor que pone True es el bake FO4 y su unico NPC con
    ''' el flag tiene material CON alpha).</para>
    ''' <para>Vive en el WRAPPER, no en el BGSM: no se serializa al material en disco.</para>
    ''' <para>⛔ NO hacerlo viajar por el camino de TEXTURAS: asignado dentro de la rama del MNAM de
    ''' ApplyTextureSetOverrides se EVAPORA cuando el TXST no trae MNAM (medido: 1.757 NPC en FO4, y SIEMPRE
    ''' en SSE, cuyo TXST no tiene MNAM).</para>
    ''' <para>Nothing (el default) = sin informar: no hay record (Wardrobe Manager, todo guardado que no sea de NPC
    ''' Manager) y el bit del bloque queda como vino. NpcMaterialResolver lo informa SIEMPRE.</para></summary>
    <Browsable(False)>
    Public Property NpcDiffuseAlphaTest As Boolean?

    ''' <summary>HECHO de la ley de la cara de Fallout 4 para esta forma: es la cara (clase Face) de un NPC sin FTST ni RACE.DFT[sexo], así
    ''' que el compose de FaceCustomization no tiene capa 0 y parte de la base nula (<see cref="FaceTintCpuCompositor.ComposeCpuPipelineSinBase"/>;
    ''' juego 0x1406EC23D -&gt; 0x1406EC3F1, CK 0x140ED69ED/69FA -&gt; 0x140ED6C3C). Lo decide NpcMaterialResolver.ApplyShapeMaterialOverrides
    ''' (una sede); lo leen el bake y el vivo. Vive en el wrapper (no en el BGSM) y viaja en <see cref="Clone"/>.</summary>
    <Browsable(False)>
    Public Property ComposeDeCaraSinBase As Boolean

    <Category("Opacity")>
    <DefaultValue(CType(128, Byte))>
    Public Property AlphaTestRef As Byte
        Get
            Return Underlying_Material.AlphaTestRef
        End Get
        Set(value As Byte)
            Underlying_Material.AlphaTestRef = value
        End Set
    End Property

    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property Decal As Boolean
        Get
            Return Underlying_Material.Decal
        End Get
        Set(value As Boolean)
            Underlying_Material.Decal = value
        End Set
    End Property


    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property DecalNoFade As Boolean
        Get
            Return Underlying_Material.DecalNoFade
        End Get
        Set(value As Boolean)
            Underlying_Material.DecalNoFade = value
        End Set
    End Property

    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property DepthBias As Boolean
        Get
            Return Underlying_Material.DepthBias
        End Get
        Set(value As Boolean)
            Underlying_Material.DepthBias = value
        End Set
    End Property

    <Category("Coloring")>
    <DefaultValue(False)>
    Public Property GrayscaleToPaletteColor As Boolean
        Get
            Return Underlying_Material.GrayscaleToPaletteColor
        End Get
        Set(value As Boolean)
            Underlying_Material.GrayscaleToPaletteColor = value
        End Set
    End Property

    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property TwoSided As Boolean
        Get
            Return Underlying_Material.TwoSided
        End Get
        Set(value As Boolean)
            Underlying_Material.TwoSided = value
        End Set
    End Property


    <Category("Specular")>
    <DefaultValue(False)>
    Public Property EnvironmentMapping As Boolean
        Get
            Return Underlying_Material.EnvironmentMapping
        End Get
        Set(value As Boolean)
            Underlying_Material.EnvironmentMapping = value
        End Set
    End Property


    <Category("Specular")>
    <DefaultValue(1.0F)>
    Public Property EnvironmentMappingMaskScale As Single
        Get
            Return Underlying_Material.EnvironmentMappingMaskScale
        End Get
        Set(value As Single)
            Underlying_Material.EnvironmentMappingMaskScale = value
        End Set
    End Property

    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property NonOccluder As Boolean
        Get
            Return Underlying_Material.NonOccluder
        End Get
        Set(value As Boolean)
            Underlying_Material.NonOccluder = value
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(False)>
    Public Property Refraction As Boolean
        Get
            Return Underlying_Material.Refraction
        End Get
        Set(value As Boolean)
            Underlying_Material.Refraction = value
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(False)>
    Public Property RefractionFalloff As Boolean
        Get
            Return Underlying_Material.RefractionFalloff
        End Get
        Set(value As Boolean)
            Underlying_Material.RefractionFalloff = value
        End Set
    End Property

    <Category("Opacity")>
    <DefaultValue(0F)>
    Public Property RefractionPower As Single
        Get
            Return Underlying_Material.RefractionPower
        End Get
        Set(value As Single)
            Underlying_Material.RefractionPower = value
        End Set
    End Property

    <Category("UVs")>
    <DefaultValue(True)>
    Public Property TileU As Boolean
        Get
            Return Underlying_Material.TileU
        End Get
        Set(value As Boolean)
            Underlying_Material.TileU = value
        End Set
    End Property

    <Category("UVs")>
    <DefaultValue(True)>
    Public Property TileV As Boolean
        Get
            Return Underlying_Material.TileV
        End Get
        Set(value As Boolean)
            Underlying_Material.TileV = value
        End Set
    End Property

    ' P1: the version drives the binary layout, so editing it freely in the grid would silently
    ' switch which fields serialize. It stays readable (and the public setter is preserved for the
    ' frozen API and the roundtrip-preserve path), but the grid shows it read-only.
    <Category("(Type)")>
    <ComponentModel.ReadOnly(True)>
    Public Property Version As UInteger
        Get
            Return Underlying_Material.Version
        End Get
        Set(value As UInteger)
            Underlying_Material.Version = value
        End Set
    End Property

    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property WetnessControlScreenSpaceReflections As Boolean
        Get
            Return Underlying_Material.WetnessControlScreenSpaceReflections
        End Get
        Set(value As Boolean)
            Underlying_Material.WetnessControlScreenSpaceReflections = value
        End Set
    End Property

    <Category("Rendering")>
    <DefaultValue(True)>
    Public Property ZBufferTest As Boolean
        Get
            Return Underlying_Material.ZBufferTest
        End Get
        Set(value As Boolean)
            Underlying_Material.ZBufferTest = value
        End Set
    End Property

    <Category("Rendering")>
    <DefaultValue(True)>
    Public Property ZBufferWrite As Boolean
        Get
            Return Underlying_Material.ZBufferWrite
        End Get
        Set(value As Boolean)
            Underlying_Material.ZBufferWrite = value
        End Set
    End Property
    <Category("Coloring")>
    <DefaultValue(1.0F)>
    Public Property GrayscaleToPaletteScale As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).GrayscaleToPaletteScale
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).BaseColorScale
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).GrayscaleToPaletteScale = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).BaseColorScale = value
            End Select
        End Set
    End Property

    <Category("Specular")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property EyeEnvironmentMapping As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).EnvironmentMappingEye
                Case GetType(BGEM)
                    Return False
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).EnvironmentMappingEye = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set

    End Property


    <Category("Specular")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property SpecularEnabled As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).SpecularEnabled
                Case GetType(BGEM)
                    Return False
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SpecularEnabled = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    <Category("UVs")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property ModelSpaceNormals As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).ModelSpaceNormals
                Case GetType(BGEM)
                    Return False
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).ModelSpaceNormals = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Emissive")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property EmitEnabled As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).EmitEnabled
                Case GetType(BGEM)
                    Return False
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).EmitEnabled = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property SubsurfaceLighting As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).SubsurfaceLighting
                Case GetType(BGEM)
                    Return False
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SubsurfaceLighting = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property
    ' Fallout 4: the backlight is Back Light Power with no condition, bBackLighting is not read (0x14216B92E..938).
    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(False)>
    <Description("Fallout 4 ignores this switch: the backlight is Back Light Power (0 = off). Used by Skyrim SE.")>
    Public Property BackLighting As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).BackLighting
                Case GetType(BGEM)
                    Return False
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).BackLighting = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property
    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property BackLightPower As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).BackLightPower
                Case GetType(BGEM)
                    Return 0
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).BackLightPower = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property
    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(False)>
    <Description("Fallout 4: no render use of this switch is known (the world's deferred lighting does not read it). Kept in a .bgsm material file; used by Skyrim SE.")>
    Public Property RimLighting As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).RimLighting
                Case GetType(BGEM)
                    Return False
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).RimLighting = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property
    ' Fallout 4: fRimPower is copied to the material (+0xB0, 0x14216B91E); no render consumer of +0xB0 found (the forward's
    ' LightingEffectParams, constant 27, not traced); in a NIF block
    ' Rimlight Power is the format marker of Backlight Power (nif.xml, LoadBinary 0x1421CE98A), always FLT_MAX from the CK and from
    ' Save_To_Shader (stream 130..139).
    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(2.0F)>
    <Description("Fallout 4: no render use of this value is known (the world's deferred lighting does not read it). In a Fallout 4 NIF the Creation Kit and this app always write FLT_MAX here. Kept in a .bgsm material file; used by Skyrim SE.")>
    Public Property RimPower As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).RimPower
                Case GetType(BGEM)
                    Return 0
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).RimPower = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property


    <Category("Emissive")>
    <DefaultValue(False)>
    Public Property Glowmap As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).Glowmap
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).Glowmap
            End Select
            Throw New Exception
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Dim bg = CType(Underlying_Material, BGSM)
                    If _slot2OfSkyrim AndAlso bg.Glowmap <> value Then
                        ' slot 2 of a Skyrim set is one path under two names (Slot2IsLightMask): it goes to the other name with the flag
                        Dim slot2 = SkyrimSlot2(bg)
                        bg.Glowmap = value
                        PutSkyrimSlot2(bg, slot2)
                    End If
                    bg.Glowmap = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).Glowmap = value
            End Select
        End Set
    End Property
    <Category("Specular")>
    <BGSMOnly()>
    <DefaultValue(1.0F)>
    Public Property Smoothness As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).Smoothness
                Case GetType(BGEM)
                    Return 0
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).Smoothness = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property


    <Category("Specular")>
    <BGSMOnly()>
    Public Property SpecularColor As Color
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return MaterialRgbToColor(CType(Underlying_Material, BGSM).SpecularColor)
                Case GetType(BGEM)
                    Return System.Drawing.Color.FromArgb(255, 255, 255, 255)
            End Select
            Throw New Exception
        End Get
        Set(value As Color)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SpecularColor = ColorToMaterialRgb(value)
                    SoltarColorDelArchivo(ColorDelArchivo.Specular)
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Emissive")>
    Public Property EmittanceColor As Color
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return MaterialRgbToColor(CType(Underlying_Material, BGSM).EmittanceColor)
                Case GetType(BGEM)
                    Return MaterialRgbToColor(CType(Underlying_Material, BGEM).EmittanceColor)
            End Select
            Throw New Exception
        End Get
        Set(value As Color)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' P3: no side-effect. The binary only persists EmittanceColor when EmitEnabled is set
                    ' (BGSM.Serialize), and the grid disables this field when EmitEnabled=False, so the
                    ' setter must not silently force EmitEnabled on a color change.
                    CType(Underlying_Material, BGSM).EmittanceColor = ColorToMaterialRgb(value)
                    SoltarColorDelArchivo(ColorDelArchivo.Emittance)
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).EmittanceColor = ColorToMaterialRgb(value)
                    SoltarFlotanteDeColor("EmittanceColor")
            End Select
        End Set
    End Property

    <Category("Specular")>
    <BGSMOnly()>
    <DefaultValue(1.0F)>
    Public Property SpecularMult As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).SpecularMult
                Case GetType(BGEM)
                    Return 1
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SpecularMult = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Emissive")>
    <BGSMOnly()>
    <DefaultValue(1.0F)>
    Public Property EmittanceMult As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).EmittanceMult
                Case GetType(BGEM)
                    Return 0
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).EmittanceMult = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Specular")>
    <BGSMOnly()>
    <DefaultValue(5.0F)>
    Public Property FresnelPower As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).FresnelPower
                Case GetType(BGEM)
                    Return 0
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).FresnelPower = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(0.3F)>
    Public Property SubsurfaceLightingRolloff As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).SubsurfaceLightingRolloff
                Case GetType(BGEM)
                    Return 0
            End Select
            Throw New Exception
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SubsurfaceLightingRolloff = value
                Case GetType(BGEM)
                    ' No action: este campo es propio de BGSM y el material de efecto no lo tiene.
                    Exit Select
            End Select
        End Set
    End Property

    ' Propiedades exclusivas BGSM

    <Category("Textures")>
    <BGSMOnly()>
    <DefaultValue("")>
    Public Property RootMaterialPath As String
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).RootMaterialPath
                Case GetType(BGEM)
                    Return ""
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As String)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).RootMaterialPath = CorrectMaterialPath(value).StripPrefix(MaterialsPrefix)
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property PBR As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).PBR
                Case GetType(BGEM)
                    Return False
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).PBR = value
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property CustomPorosity As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).CustomPorosity
                Case GetType(BGEM)
                    Return False
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).CustomPorosity = value
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property PorosityValue As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).PorosityValue
                Case GetType(BGEM)
                    Return 0
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).PorosityValue = value
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property Hair As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).Hair
                Case GetType(BGEM)
                    Return False
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).Hair = value
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    Public Property HairTintColor As Color
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return MaterialRgbToColor(CType(Underlying_Material, BGSM).HairTintColor)
                Case GetType(BGEM)
                    Return Color.Black
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Color)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).HairTintColor = ColorToMaterialRgb(value)
                    SoltarColorDelArchivo(ColorDelArchivo.HairTint)
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    ''' <summary>Multiplicador de runtime (NO se serializa) aplicado al tint del material al convertirlo a color
    ''' FLOAT, tanto al escribir el shader del NIF (bake) como al subir el uniform del render. Default 1.0.
    ''' <para>Motivo: el storage del material son 3 BYTES (techo duro 255 = 1.0) pero el dominio del shader no
    ''' esta acotado a 1.0. La convencion SSE de pelo dobla el color del CLFM y el CK hace ese x2 EN FLOAT, asi
    ''' que doblar en espacio byte clampeaba y perdia el exceso. Este factor sube el x2 al dominio float y
    ''' elimina el clamp estructural.</para>
    ''' <para>⚠ï¸ HairTintColor y SkinTintColor comparten el MISMO storage BGSM, asi que el factor aplica a los
    ''' dos por igual, que es exactamente lo que hacia el x2 en bytes. Quien lo setea debe hacerlo
    ''' explicitamente (tambien a 1.0F) para no arrastrar estado si el material se reutiliza.</para></summary>
    <Browsable(False)>
    Public Property TintColorScale As Single = 1.0F

    ''' <summary>Runtime marker (not serialized): a RaceMenu skin override explicitly set <see cref="SkinTintColor"/>
    ''' via its key-7 tint, so the per-actor QNAM skin-tone pass (NpcFaceTintResolver) must NOT overwrite it — in
    ''' skee a skin override replays over the base skin tone, so the override wins. Set per render on the fresh
    ''' material by NpcMaterialResolver.</summary>
    <Browsable(False)>
    Public Property SkinTintFromOverride As Boolean = False

    <Category("Coloring")>
    <BGSMOnly()>
    Public Property SkinTintColor As Color
        Get
            ' BGSM uses HairTintColor field for both hair and skin tint
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return MaterialRgbToColor(CType(Underlying_Material, BGSM).HairTintColor)
                Case GetType(BGEM)
                    Return Color.White
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Color)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).HairTintColor = ColorToMaterialRgb(value)
                    SoltarColorDelArchivo(ColorDelArchivo.HairTint)
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property Tree As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).Tree
                Case GetType(BGEM)
                    Return False
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).Tree = value
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property Facegen As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).Facegen
                Case GetType(BGEM)
                    Return False
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).Facegen = value
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property SkinTint As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).SkinTint
                Case GetType(BGEM)
                    Return False
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).SkinTint = value
                Case GetType(BGEM)
                    ' No action
                    Exit Select
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property
    ' Propiedades exclusivas BGEM

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property FalloffEnabled As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return False
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).FalloffEnabled
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).FalloffEnabled = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property FalloffColorEnabled As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return False
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).FalloffColorEnabled
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).FalloffColorEnabled = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(1.0F)>
    Public Property FalloffStartAngle As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return 0
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).FalloffStartAngle
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).FalloffStartAngle = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(1.0F)>
    Public Property FalloffStopAngle As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return 0
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).FalloffStopAngle
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).FalloffStopAngle = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(0F)>
    Public Property FalloffStartOpacity As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return 0
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).FalloffStartOpacity
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).FalloffStartOpacity = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(0F)>
    Public Property FalloffStopOpacity As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return 0
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).FalloffStopOpacity
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).FalloffStopOpacity = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(1.0F)>
    Public Property LightingInfluence As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return 0
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).LightingInfluence
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).LightingInfluence = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property GrayscaleToPaletteAlpha As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return False
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).GrayscaleToPaletteAlpha
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).GrayscaleToPaletteAlpha = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGEMOnly>
    Public Property BaseColor As Color
        Get
            ' BGEM.BaseColor is RGB-only; BGEM.Alpha carries opacity separately.
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return System.Drawing.Color.FromArgb(255, 255, 255, 255)
                Case GetType(BGEM)
                    Dim bgem = CType(Underlying_Material, BGEM)
                    Return MaterialRgbToColor(bgem.BaseColor, ClampByte(bgem.Alpha * 255))
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Color)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    Dim bgem = CType(Underlying_Material, BGEM)
                    bgem.BaseColor = ColorToMaterialRgb(value)
                    SoltarColorDelArchivo(ColorDelArchivo.Base)
                    bgem.Alpha = value.A / 255.0F
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Coloring")>
    <BGEMOnly>
    <DefaultValue(1.0F)>
    Public Property BaseColorScale As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return 0
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).BaseColorScale
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).BaseColorScale = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property BloodEnabled As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return False
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).BloodEnabled
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).BloodEnabled = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property


    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property EffectLightingEnabled As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return False
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).EffectLightingEnabled
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).EffectLightingEnabled = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property SoftEnabled As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return False
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).SoftEnabled
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).SoftEnabled = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(100.0F)>
    Public Property SoftDepth As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return 0
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).SoftDepth
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).SoftDepth = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property EffectPbrSpecular As Boolean
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return False
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).EffectPbrSpecular
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Boolean)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    ' No action
                    Exit Select
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).EffectPbrSpecular = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Emissive")>
    <DefaultValue(0F)>
    Public Property AdaptativeEmissive_ExposureOffset As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).AdaptativeEmissive_ExposureOffset
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).AdaptativeEmissive_ExposureOffset
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).AdaptativeEmissive_ExposureOffset = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).AdaptativeEmissive_ExposureOffset = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Emissive")>
    <DefaultValue(0F)>
    Public Property AdaptativeEmissive_FinalExposureMin As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).AdaptativeEmissive_FinalExposureMin
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).AdaptativeEmissive_FinalExposureMin
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).AdaptativeEmissive_FinalExposureMin = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).AdaptativeEmissive_FinalExposureMin = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    <Category("Emissive")>
    <DefaultValue(0F)>
    Public Property AdaptativeEmissive_FinalExposureMax As Single
        Get
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    Return CType(Underlying_Material, BGSM).AdaptativeEmissive_FinalExposureMax
                Case GetType(BGEM)
                    Return CType(Underlying_Material, BGEM).AdaptativeEmissive_FinalExposureMax
                Case Else
                    Throw New Exception
            End Select
        End Get
        Set(value As Single)
            Select Case Underlying_Material.GetType
                Case GetType(BGSM)
                    CType(Underlying_Material, BGSM).AdaptativeEmissive_FinalExposureMax = value
                Case GetType(BGEM)
                    CType(Underlying_Material, BGEM).AdaptativeEmissive_FinalExposureMax = value
                Case Else
                    Throw New Exception
            End Select
        End Set
    End Property

    ' ====================================================================================
    ' Campos antes NO expuestos (requisito F). El gating por (tipo, versión) lo aplica
    ' FieldGates / FilterProperties; estas propiedades solo exponen el campo del material.
    ' Los que ya tienen mapeo en Create/Save (flags) no necesitan tocar el bridge aquí.
    ' ====================================================================================

    ' --- BaseMaterialFile ---
    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property ScreenSpaceReflections As Boolean
        Get
            Return Underlying_Material.ScreenSpaceReflections
        End Get
        Set(value As Boolean)
            Underlying_Material.ScreenSpaceReflections = value
        End Set
    End Property

    ' --- BGSM-only ---
    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property EnableEditorAlphaRef As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.EnableEditorAlphaRef, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.EnableEditorAlphaRef = value
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property AnisoLighting As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.AnisoLighting, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.AnisoLighting = value
        End Set
    End Property

    <Category("Emissive")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property ExternalEmittance As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.ExternalEmittance, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.ExternalEmittance = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property ReceiveShadows As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.ReceiveShadows, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.ReceiveShadows = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property HideSecret As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.HideSecret, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.HideSecret = value
        End Set
    End Property

    ''' <summary>Respaldo del bit <c>Cast_Shadows</c> (SF1 bit 9) del NIF, para los materiales que NO
    ''' son BGSM.
    ''' <para>EXISTE PORQUE EL CAMPO NO ESTA EN EL FORMATO BGEM. `Cast Shadows` es un campo del
    ''' archivo .bgsm; el .bgem no lo tiene. Pero el BIT SI ESTA EN EL NIF, para cualquier
    ''' BSShaderProperty, y hay que leerlo de ahi: un getter que haga
    ''' <c>TryCast(Underlying_Material, BGSM)?.CastShadows</c> con fallback a <c>False</c> reporta False para
    ''' TODO material de effect shader sin mirar el NIF ⇒ ninguna shape con BSEffectShaderProperty proyecta
    ''' sombra jamas, aunque el bit este prendido.</para>
    ''' <para>La regla que se respeta es la del proyecto: <b>en FO4 el material PISA al NIF</b> — pero
    ''' solo para los campos que el material TIENE. Si el formato no lo tiene, manda el NIF.</para>
    ''' </summary>
    Private _castShadowsDelNif As Boolean = False

    ''' <summary>Proyecta sombra. En BGSM sale del campo del material; en BGEM (que no tiene ese campo)
    ''' sale del bit <c>Cast_Shadows</c> de SF1 del NIF, que es game-aware — SK y FO4 comparten el
    ''' <c>1 &lt;&lt; 9</c>, ver <see cref="CastShadowsFlagValue"/>.
    ''' <para>⛔ NO marcarla <c>&lt;BGSMOnly&gt;</c>: el property grid la ocultaria para BGEM, donde el usuario
    ''' no podria ni verla ni corregirla. Aplica a los DOS tipos.</para>
    ''' </summary>
    <Category("Rendering")>
    <DefaultValue(False)>
    Public Property CastShadows As Boolean
        Get
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then Return bgsm.CastShadows
            Return _castShadowsDelNif
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.CastShadows = value
            ' Se guarda SIEMPRE, no solo cuando no hay BGSM: asi el valor sobrevive si el material se
            ' reemplaza por uno de otro tipo, y el camino de escritura del effect shader tiene de donde
            ' sacarlo sin preguntar por el tipo.
            _castShadowsDelNif = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property DissolveFade As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.DissolveFade, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.DissolveFade = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property AssumeShadowmask As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.AssumeShadowmask, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.AssumeShadowmask = value
        End Set
    End Property

    <Category("Specular")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property EnvironmentMappingWindow As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.EnvironmentMappingWindow, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.EnvironmentMappingWindow = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property Tessellate As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.Tessellate, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.Tessellate = value
        End Set
    End Property

    <Category("Specular")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property SkewSpecularAlpha As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.SkewSpecularAlpha, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.SkewSpecularAlpha = value
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property Terrain As Boolean
        ' BGSM.Terrain flag (BSLightingShaderType MultitextureLandscape). Gate v>=3 → no persistible en FO4 v2.
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.Terrain, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.Terrain = value
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property TerrainThresholdFalloff As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TerrainThresholdFalloff, 0.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TerrainThresholdFalloff = value
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property TerrainTilingDistance As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TerrainTilingDistance, 0.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TerrainTilingDistance = value
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property TerrainRotationAngle As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TerrainRotationAngle, 0.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TerrainRotationAngle = value
        End Set
    End Property

    <Category("Coloring")>
    <BGSMOnly()>
    Public Property TerrainUnkInt1 As UInteger
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.UnkInt1, 0UI)
        End Get
        Set(value As UInteger)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.UnkInt1 = value
        End Set
    End Property

    <Category("UVs")>
    <BGSMOnly()>
    <DefaultValue(-0.5F)>
    Public Property DisplacementTextureBias As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.DisplacementTextureBias, -0.5F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.DisplacementTextureBias = value
        End Set
    End Property

    <Category("UVs")>
    <BGSMOnly()>
    <DefaultValue(10.0F)>
    Public Property DisplacementTextureScale As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.DisplacementTextureScale, 10.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.DisplacementTextureScale = value
        End Set
    End Property

    <Category("UVs")>
    <BGSMOnly()>
    <DefaultValue(1.0F)>
    Public Property TessellationPnScale As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TessellationPnScale, 1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TessellationPnScale = value
        End Set
    End Property

    <Category("UVs")>
    <BGSMOnly()>
    <DefaultValue(1.0F)>
    Public Property TessellationBaseFactor As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TessellationBaseFactor, 1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TessellationBaseFactor = value
        End Set
    End Property

    <Category("UVs")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property TessellationFadeDistance As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TessellationFadeDistance, 0.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TessellationFadeDistance = value
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property Translucency As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.Translucency, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.Translucency = value
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property TranslucencyThickObject As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TranslucencyThickObject, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TranslucencyThickObject = value
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property TranslucencyMixAlbedoWithSubsurfaceColor As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TranslucencyMixAlbedoWithSubsurfaceColor, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TranslucencyMixAlbedoWithSubsurfaceColor = value
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    Public Property TranslucencySubsurfaceColor As Color
        Get
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            Return If(bgsm IsNot Nothing, MaterialRgbToColor(bgsm.TranslucencySubsurfaceColor), Color.Black)
        End Get
        Set(value As Color)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TranslucencySubsurfaceColor = ColorToMaterialRgb(value)
            SoltarFlotanteDeColor("TranslucencySubsurfaceColor")
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property TranslucencyTransmissiveScale As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TranslucencyTransmissiveScale, 0.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TranslucencyTransmissiveScale = value
        End Set
    End Property

    <Category("Lighting")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property TranslucencyTurbulence As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.TranslucencyTurbulence, 0.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.TranslucencyTurbulence = value
        End Set
    End Property

    <Category("Emissive")>
    <BGSMOnly()>
    <DefaultValue(0F)>
    Public Property LumEmittance As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.LumEmittance, 0.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.LumEmittance = value
        End Set
    End Property

    <Category("Emissive")>
    <BGSMOnly()>
    <DefaultValue(False)>
    Public Property UseAdaptativeEmissive As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.UseAdaptativeEmissive, False)
        End Get
        Set(value As Boolean)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.UseAdaptativeEmissive = value
        End Set
    End Property

    ' Wetness raw (6 campos) editables. El sentinel -1 = heredar de RootMaterialPath/template
    ' (la cadena la resuelve ResolveEffectiveWetness; los Resolved* Browsable(False) los consume el render).
    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(-1.0F)>
    Public Property WetnessControlSpecScale As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.WetnessControlSpecScale, -1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.WetnessControlSpecScale = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(-1.0F)>
    Public Property WetnessControlSpecPowerScale As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.WetnessControlSpecPowerScale, -1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.WetnessControlSpecPowerScale = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(-1.0F)>
    Public Property WetnessControlSpecMinvar As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.WetnessControlSpecMinvar, -1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.WetnessControlSpecMinvar = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(-1.0F)>
    Public Property WetnessControlEnvMapScale As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.WetnessControlEnvMapScale, -1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.WetnessControlEnvMapScale = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(-1.0F)>
    Public Property WetnessControlFresnelPower As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.WetnessControlFresnelPower, -1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.WetnessControlFresnelPower = value
        End Set
    End Property

    <Category("Rendering")>
    <BGSMOnly()>
    <DefaultValue(-1.0F)>
    Public Property WetnessControlMetalness As Single
        Get
            Return If(TryCast(Underlying_Material, BGSM)?.WetnessControlMetalness, -1.0F)
        End Get
        Set(value As Single)
            Dim bgsm = TryCast(Underlying_Material, BGSM)
            If bgsm IsNot Nothing Then bgsm.WetnessControlMetalness = value
        End Set
    End Property

    ' --- BGEM-only ---
    <Category("Effect (BGEM)")>
    <BGEMOnly>
    Public Property EnvmapMinLOD As Byte
        Get
            Return If(TryCast(Underlying_Material, BGEM)?.EnvmapMinLOD, CByte(0))
        End Get
        Set(value As Byte)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.EnvmapMinLOD = value
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(False)>
    Public Property GlassEnabled As Boolean
        Get
            Return If(TryCast(Underlying_Material, BGEM)?.GlassEnabled, False)
        End Get
        Set(value As Boolean)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.GlassEnabled = value
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    Public Property GlassFresnelColor As Color
        Get
            Dim bgem = TryCast(Underlying_Material, BGEM)
            Return If(bgem IsNot Nothing, MaterialRgbToColor(bgem.GlassFresnelColor), DefaultWhite)
        End Get
        Set(value As Color)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.GlassFresnelColor = ColorToMaterialRgb(value)
            SoltarFlotanteDeColor("GlassFresnelColor")
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(0.05F)>
    Public Property GlassRefractionScaleBase As Single
        Get
            Return If(TryCast(Underlying_Material, BGEM)?.GlassRefractionScaleBase, 0.05F)
        End Get
        Set(value As Single)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.GlassRefractionScaleBase = value
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(0.4F)>
    Public Property GlassBlurScaleBase As Single
        Get
            Return If(TryCast(Underlying_Material, BGEM)?.GlassBlurScaleBase, 0.4F)
        End Get
        Set(value As Single)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.GlassBlurScaleBase = value
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue(1.0F)>
    Public Property GlassBlurScaleFactor As Single
        Get
            Return If(TryCast(Underlying_Material, BGEM)?.GlassBlurScaleFactor, 1.0F)
        End Get
        Set(value As Single)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.GlassBlurScaleFactor = value
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue("")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property GlassRoughnessScratch As String
        Get
            Return If(TryCast(Underlying_Material, BGEM)?.GlassRoughnessScratch, "")
        End Get
        Set(value As String)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.GlassRoughnessScratch = value
        End Set
    End Property

    <Category("Effect (BGEM)")>
    <BGEMOnly>
    <DefaultValue("")>
    <Editor(GetType(DictionaryFilePickerEditor), GetType(UITypeEditor))>
    Public Property GlassDirtOverlay As String
        Get
            Return If(TryCast(Underlying_Material, BGEM)?.GlassDirtOverlay, "")
        End Get
        Set(value As String)
            Dim bgem = TryCast(Underlying_Material, BGEM)
            If bgem IsNot Nothing Then bgem.GlassDirtOverlay = value
        End Set
    End Property

    ' TIPO Y FLAGS ESTAN DESACOPLADOS: el tipo se lee/escribe fiel del shader (Create/Save) y los flags se
    ' editan independientes en el grid. NO derivar el tipo desde los flags ni al reves.

    ' P1 — Versiones. El probe (25.082 materiales reales) solo observó v1/v2; vanilla = v2.
    ' Crear material (FO4 y contenedor Skyrim opción (b)) ⇒ siempre v2. El roundtrip preserva
    ' la versión leída (v1 parsea idéntico a v2 en MaterialLib). FO76 (v>2) está FUERA DE ALCANCE: no
    ' agregar constantes de versión ni escalados por versión sin respaldo en datos reales.
    Private Const MaterialVersionFO4 As UInteger = 2UI

    Public Shared Function DefaultMaterialVersionForNif(Nif As Nifcontent_Class_Manolo) As UInteger
        Return MaterialVersionFO4
    End Function

    ' ====================================================================================
    ' FieldGates - tabla estatica data-driven. Una entrada por propiedad del grid que necesita gating MAS ALLA
    ' del applies-to por tipo (las que solo necesitan eso siguen gateadas por los atributos BGSMOnly/BGEMOnly).
    ' Cada ventana de version sale de la columna "Gate binario" del spec.
    '  - Persistible si Version >= Min y < MaxExcl para el tipo actual; fuera de la ventana, DISABLED.
    '  - EnabledWhen: DISABLED cuando el flag habilitador esta off.  VisibleWhen: HIDDEN si el predicado es falso.
    '  - SkyrimOnly: HIDDEN salvo en Skyrim.
    ' ====================================================================================
    Private Const NoMaxVersion As UInteger = UInteger.MaxValue

    Private Shared Function Gate(applies As FieldApplies,
                                 Optional bgsmMin As UInteger = 0UI, Optional bgsmMaxExcl As UInteger = NoMaxVersion,
                                 Optional bgemMin As UInteger = 0UI, Optional bgemMaxExcl As UInteger = NoMaxVersion,
                                 Optional enabledWhen As Func(Of FO4UnifiedMaterial_Class, Boolean) = Nothing,
                                 Optional visibleWhen As Func(Of FO4UnifiedMaterial_Class, Boolean) = Nothing,
                                 Optional skyrimOnly As Boolean = False,
                                 Optional bgsmSkyrimSidecarBypass As Boolean = False) As FieldGate
        Return New FieldGate With {
            .AppliesTo = applies,
            .BgsmMinVersion = bgsmMin, .BgsmMaxExclusive = bgsmMaxExcl,
            .BgemMinVersion = bgemMin, .BgemMaxExclusive = bgemMaxExcl,
            .EnabledWhen = enabledWhen, .VisibleWhen = visibleWhen, .SkyrimOnly = skyrimOnly,
            .BgsmSkyrimSidecarBypass = bgsmSkyrimSidecarBypass}
    End Function

    Public Shared ReadOnly FieldGates As Dictionary(Of String, FieldGate) = BuildFieldGates()

    ''' <summary>A que tipo de material pertenece una propiedad del wrapper: la tabla <see cref="FieldGates"/> si la
    ''' nombra, si no los atributos <see cref="BGSMOnlyAttribute"/> / <see cref="BGEMOnlyAttribute"/>, y si no Both.
    ''' <para>⛔ SEDE UNICA. La usan el grid (<c>FO4UnifiedMaterialDescriptor.FilterProperties</c>) y la conversion
    ''' de familia de shader (<see cref="ConvertidoA"/>). Dos copias de esta clasificacion envejecen distinto y la
    ''' conversion copiaria campos que el grid ya no muestra (o al reves).</para></summary>
    Public Shared Function AplicaA(prop As PropertyDescriptor) As FieldApplies
        Return AplicaA(prop.Name,
                       prop.Attributes(GetType(BGSMOnlyAttribute)) IsNot Nothing,
                       prop.Attributes(GetType(BGEMOnlyAttribute)) IsNot Nothing)
    End Function

    Public Shared Function AplicaA(prop As PropertyInfo) As FieldApplies
        Return AplicaA(prop.Name,
                       prop.GetCustomAttribute(Of BGSMOnlyAttribute)() IsNot Nothing,
                       prop.GetCustomAttribute(Of BGEMOnlyAttribute)() IsNot Nothing)
    End Function

    Private Shared Function AplicaA(nombre As String, bgsmOnly As Boolean, bgemOnly As Boolean) As FieldApplies
        Dim gate As FieldGate = Nothing
        If FieldGates.TryGetValue(nombre, gate) Then Return gate.AppliesTo
        If bgsmOnly Then Return FieldApplies.BGSM
        If bgemOnly Then Return FieldApplies.BGEM
        Return FieldApplies.Both
    End Function

    Private Shared Function BuildFieldGates() As Dictionary(Of String, FieldGate)
        Dim g As New Dictionary(Of String, FieldGate)(StringComparer.Ordinal)

        ' --- BaseMaterialFile-level version gates ---
        g(NameOf(DepthBias)) = Gate(FieldApplies.Both, bgsmMin:=10UI, bgemMin:=10UI)         ' v>=10
        ' MaskWrites: v>=6. Visible pero deshabilitado en v2 (requisito C).
        g(NameOf(MaskWrites)) = Gate(FieldApplies.Both, bgsmMin:=6UI, bgemMin:=6UI)

        ' --- Texturas BGSM con gate de versión (v>2 ⇒ no persistible en FO4 v2) ---
        ' SpecularTexture/LightingTexture: BGSM gate v>2 (Min=3); BGEM gate v>=11. GlowTexture:
        ' BGSM incondicional; BGEM v>=11. Por eso ventanas separadas por tipo.
        g(NameOf(SpecularTexture)) = Gate(FieldApplies.Both, bgsmMin:=3UI, bgemMin:=11UI)
        ' LightingTexture/FlowTexture BGSM: v>2 en binario, PERO en Skyrim (opción b) son los
        ' texset slots SSE 6/5 — Save_To_Shader los persiste al NIF y Save_To_Bgsm al sidecar,
        ' así que el bypass los mantiene editables en modo Skyrim a v2.
        g(NameOf(LightingTexture)) = Gate(FieldApplies.Both, bgsmMin:=3UI, bgemMin:=11UI, bgsmSkyrimSidecarBypass:=True)
        g(NameOf(GlowTexture)) = Gate(FieldApplies.Both, bgsmMin:=0UI, bgemMin:=11UI)
        g(NameOf(FlowTexture)) = Gate(FieldApplies.BGSM, bgsmMin:=3UI, bgsmSkyrimSidecarBypass:=True) ' BGSM v>2
        g(NameOf(DistanceFieldAlphaTexture)) = Gate(FieldApplies.BGSM, bgsmMin:=17UI)          ' BGSM v>=17

        ' --- BGSM flags/scalars con gate de versión ---
        g(NameOf(PBR)) = Gate(FieldApplies.BGSM, bgsmMin:=3UI)                                 ' v>2
        g(NameOf(CustomPorosity)) = Gate(FieldApplies.BGSM, bgsmMin:=9UI)                      ' v>=9
        g(NameOf(PorosityValue)) = Gate(FieldApplies.BGSM, bgsmMin:=9UI)                       ' v>=9
        g(NameOf(LumEmittance)) = Gate(FieldApplies.BGSM, bgsmMin:=12UI)                       ' v>=12
        g(NameOf(UseAdaptativeEmissive)) = Gate(FieldApplies.BGSM, bgsmMin:=13UI)              ' v>=13
        g(NameOf(Translucency)) = Gate(FieldApplies.BGSM, bgsmMin:=8UI)                        ' v>=8
        g(NameOf(TranslucencyThickObject)) = Gate(FieldApplies.BGSM, bgsmMin:=8UI)
        g(NameOf(TranslucencyMixAlbedoWithSubsurfaceColor)) = Gate(FieldApplies.BGSM, bgsmMin:=8UI)
        g(NameOf(TranslucencySubsurfaceColor)) = Gate(FieldApplies.BGSM, bgsmMin:=8UI)
        g(NameOf(TranslucencyTransmissiveScale)) = Gate(FieldApplies.BGSM, bgsmMin:=8UI)
        g(NameOf(TranslucencyTurbulence)) = Gate(FieldApplies.BGSM, bgsmMin:=8UI)
        ' RimLighting/RimPower/BackLightPower/SubsurfaceLighting*/BackLighting: v<8 (presentes en FO4 v2).
        g(NameOf(RimLighting)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=8UI)
        g(NameOf(RimPower)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=8UI)
        g(NameOf(BackLightPower)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=8UI)
        g(NameOf(SubsurfaceLighting)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=8UI)
        g(NameOf(SubsurfaceLightingRolloff)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=8UI)
        g(NameOf(BackLighting)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=8UI)
        ' EnvironmentMappingWindow/EyeEnvironmentMapping: v<7 (presentes en FO4 v2).
        g(NameOf(EnvironmentMappingWindow)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=7UI)
        g(NameOf(EyeEnvironmentMapping)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=7UI)
        ' Displacement/Tessellation*: v<3 (presentes en FO4 v2).
        g(NameOf(DisplacementTextureBias)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=3UI)
        g(NameOf(DisplacementTextureScale)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=3UI)
        g(NameOf(TessellationPnScale)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=3UI)
        g(NameOf(TessellationBaseFactor)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=3UI)
        g(NameOf(TessellationFadeDistance)) = Gate(FieldApplies.BGSM, bgsmMaxExcl:=3UI)
        ' SkewSpecularAlpha: v>=1 ⇒ persistible en FO4 v2 (sin gate de disable).
        ' Terrain + campos: v>=3 (no persistible en FO4 v2); además los 4 escalares solo con Terrain=True.
        g(NameOf(Terrain)) = Gate(FieldApplies.BGSM, bgsmMin:=3UI)
        g(NameOf(TerrainThresholdFalloff)) = Gate(FieldApplies.BGSM, bgsmMin:=3UI, enabledWhen:=Function(m) m.Terrain)
        g(NameOf(TerrainTilingDistance)) = Gate(FieldApplies.BGSM, bgsmMin:=3UI, enabledWhen:=Function(m) m.Terrain)
        g(NameOf(TerrainRotationAngle)) = Gate(FieldApplies.BGSM, bgsmMin:=3UI, enabledWhen:=Function(m) m.Terrain)
        ' UnkInt1: solo v==3 AND Terrain.
        g(NameOf(TerrainUnkInt1)) = Gate(FieldApplies.BGSM, bgsmMin:=3UI, bgsmMaxExcl:=4UI, enabledWhen:=Function(m) m.Terrain)

        ' --- BGSM/BGEM compartidas con gate distinto por tipo ---
        ' EmittanceColor: BGSM condicional-por-valor EmitEnabled (persistible en v2 si EmitEnabled);
        ' BGEM gate v>=11 (no persistible en FO4 v2). En BGEM no hay EmitEnabled (P3 no aplica).
        g(NameOf(EmittanceColor)) = Gate(FieldApplies.Both, bgemMin:=11UI,
                                         enabledWhen:=Function(m) (Not m.IsBGSM()) OrElse m.EmitEnabled)
        ' Glowmap: BGSM incondicional; BGEM v>=16.
        g(NameOf(Glowmap)) = Gate(FieldApplies.Both, bgemMin:=16UI)
        ' AdaptativeEmissive_*: BGSM v>=13; BGEM v>=15.
        g(NameOf(AdaptativeEmissive_ExposureOffset)) = Gate(FieldApplies.Both, bgsmMin:=13UI, bgemMin:=15UI)
        g(NameOf(AdaptativeEmissive_FinalExposureMin)) = Gate(FieldApplies.Both, bgsmMin:=13UI, bgemMin:=15UI)
        g(NameOf(AdaptativeEmissive_FinalExposureMax)) = Gate(FieldApplies.Both, bgsmMin:=13UI, bgemMin:=15UI)

        ' --- BGEM-only con gate de versión ---
        g(NameOf(EffectPbrSpecular)) = Gate(FieldApplies.BGEM, bgemMin:=20UI)                  ' v>=20
        g(NameOf(GlassEnabled)) = Gate(FieldApplies.BGEM, bgemMin:=21UI)                       ' v>=21
        g(NameOf(GlassRoughnessScratch)) = Gate(FieldApplies.BGEM, bgemMin:=21UI)
        g(NameOf(GlassDirtOverlay)) = Gate(FieldApplies.BGEM, bgemMin:=21UI)
        ' Glass color/escala: v>=21 AND GlassEnabled (BlurScaleFactor v>=22).
        g(NameOf(GlassFresnelColor)) = Gate(FieldApplies.BGEM, bgemMin:=21UI, enabledWhen:=Function(m) m.GlassEnabled)
        g(NameOf(GlassBlurScaleBase)) = Gate(FieldApplies.BGEM, bgemMin:=21UI, enabledWhen:=Function(m) m.GlassEnabled)
        g(NameOf(GlassRefractionScaleBase)) = Gate(FieldApplies.BGEM, bgemMin:=21UI, enabledWhen:=Function(m) m.GlassEnabled)
        g(NameOf(GlassBlurScaleFactor)) = Gate(FieldApplies.BGEM, bgemMin:=22UI, enabledWhen:=Function(m) m.GlassEnabled)

        ' --- Aliases / visibilidad ---
        ' GrayscaleToPaletteScale: solo BGSM en el grid (en BGEM el storage es BaseColorScale, expuesto aparte).
        g(NameOf(GrayscaleToPaletteScale)) = Gate(FieldApplies.BGSM)
        ' BaseColorScale: solo BGEM (ya BGEMOnly, redundante pero explícito).
        g(NameOf(BaseColorScale)) = Gate(FieldApplies.BGEM)
        ' SkinTintColor: visible solo si SkinTint=True (alias del mismo storage que HairTintColor).
        g(NameOf(SkinTintColor)) = Gate(FieldApplies.BGSM, visibleWhen:=Function(m) m.SkinTint)
        ' DetailMaskTexture / TintMaskTexture: aliases de slot SSE; visibles solo en Skyrim.
        g(NameOf(DetailMaskTexture)) = Gate(FieldApplies.BGSM, skyrimOnly:=True)
        g(NameOf(TintMaskTexture)) = Gate(FieldApplies.BGSM, skyrimOnly:=True)

        ' --- Campos IGNORADOS POR EL MOTOR (gate por JUEGO, no por version) ---
        ' No es un gate de persistencia: el campo se serializa igual. Se deshabilita porque en FO4 editarlo no
        ' produce ningun cambio, ni en el juego ni en el preview, y dejarlo editable hacia creer lo contrario.
        ' SpecularColor: en FO4 el motor lo carga y lo sube a una constante, pero NINGUN pixel shader lo lee
        ' (barrido sobre la poblacion COMPLETA de los 974 PS que consumen BGSM). El unico multiplicador de 3
        ' componentes del specular en el forward es el color de LUZ; confirmado in-game.
        ' En SKYRIM si se usa, y por eso el gate es POR JUEGO en vez de un Browsable(False).
        ' ⚠ï¸ Alcance honesto: en SSE esta medido sobre una MUESTRA de PS, no sobre la poblacion completa - alcanza
        ' para afirmar que hay camino, no para cuantificar en cuantas tecnicas.
        g(NameOf(SpecularColor)) = Gate(FieldApplies.BGSM,
                                        enabledWhen:=Function(m) Config_App.Current.Game = Config_App.Game_Enum.Skyrim)

        Return g
    End Function

    Public Structure AlphaBlendTuple
        Public Enabled As Boolean
        Public Src As NiflySharp.Enums.AlphaFunction
        Public Dst As NiflySharp.Enums.AlphaFunction
    End Structure

    Public Shared Function CanonicalTuple(mode As AlphaBlendModeType) As AlphaBlendTuple
        Select Case mode
            Case AlphaBlendModeType.None
                Return New AlphaBlendTuple With {.Enabled = False, .Src = NiflySharp.Enums.AlphaFunction.ONE, .Dst = NiflySharp.Enums.AlphaFunction.ZERO}
            Case AlphaBlendModeType.Standard
                Return New AlphaBlendTuple With {.Enabled = True, .Src = NiflySharp.Enums.AlphaFunction.SRC_ALPHA, .Dst = NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA}
            Case AlphaBlendModeType.Additive
                Return New AlphaBlendTuple With {.Enabled = True, .Src = NiflySharp.Enums.AlphaFunction.SRC_ALPHA, .Dst = NiflySharp.Enums.AlphaFunction.ONE}
            Case AlphaBlendModeType.Multiplicative
                Return New AlphaBlendTuple With {.Enabled = True, .Src = NiflySharp.Enums.AlphaFunction.DEST_COLOR, .Dst = NiflySharp.Enums.AlphaFunction.ZERO}
            Case Else
                ' Unknown: no canonical tuple. Caller should not invoke for Unknown.
                Return New AlphaBlendTuple With {.Enabled = False, .Src = NiflySharp.Enums.AlphaFunction.SRC_ALPHA, .Dst = NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA}
        End Select
    End Function

    Public Shared Function ClassifyTuple(enabled As Boolean, src As NiflySharp.Enums.AlphaFunction, dst As NiflySharp.Enums.AlphaFunction) As AlphaBlendModeType
        If Not enabled AndAlso src = NiflySharp.Enums.AlphaFunction.ONE AndAlso dst = NiflySharp.Enums.AlphaFunction.ZERO Then
            Return AlphaBlendModeType.None
        End If
        If enabled AndAlso src = NiflySharp.Enums.AlphaFunction.SRC_ALPHA AndAlso dst = NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA Then
            Return AlphaBlendModeType.Standard
        End If
        If enabled AndAlso src = NiflySharp.Enums.AlphaFunction.SRC_ALPHA AndAlso dst = NiflySharp.Enums.AlphaFunction.ONE Then
            Return AlphaBlendModeType.Additive
        End If
        If enabled AndAlso src = NiflySharp.Enums.AlphaFunction.DEST_COLOR AndAlso dst = NiflySharp.Enums.AlphaFunction.ZERO Then
            Return AlphaBlendModeType.Multiplicative
        End If
        Return AlphaBlendModeType.Unknown
    End Function

    Public Structure MaterialFileBlend
        Public Byte0 As Boolean
        Public Src As NiflySharp.Enums.AlphaFunction
        Public Dst As NiflySharp.Enums.AlphaFunction
    End Structure

    ''' <summary>The EXACT bytes a .bgsm/.bgem stores for an alpha-blend mode (blend byte, src, dst), as MaterialLib
    ''' reads and writes them (BaseMaterialFile.cs:363-427: Unknown (0,6,7), None (0,0,0), Standard (1,6,7),
    ''' Additive (1,6,0), Multiplicative (1,4,1)). The src/dst words use the NiAlphaProperty AlphaFunction numbering.
    ''' Distinct from CanonicalTuple, which is the EDITOR/WRITER meaning of the enum.</summary>
    Public Shared Function MaterialFileBlendTuple(mode As AlphaBlendModeType) As MaterialFileBlend
        Select Case mode
            Case AlphaBlendModeType.None
                Return New MaterialFileBlend With {.Byte0 = False, .Src = CType(0, NiflySharp.Enums.AlphaFunction), .Dst = CType(0, NiflySharp.Enums.AlphaFunction)}
            Case AlphaBlendModeType.Standard
                Return New MaterialFileBlend With {.Byte0 = True, .Src = CType(6, NiflySharp.Enums.AlphaFunction), .Dst = CType(7, NiflySharp.Enums.AlphaFunction)}
            Case AlphaBlendModeType.Additive
                Return New MaterialFileBlend With {.Byte0 = True, .Src = CType(6, NiflySharp.Enums.AlphaFunction), .Dst = CType(0, NiflySharp.Enums.AlphaFunction)}
            Case AlphaBlendModeType.Multiplicative
                Return New MaterialFileBlend With {.Byte0 = True, .Src = CType(4, NiflySharp.Enums.AlphaFunction), .Dst = CType(1, NiflySharp.Enums.AlphaFunction)}
            Case Else
                Return New MaterialFileBlend With {.Byte0 = False, .Src = CType(6, NiflySharp.Enums.AlphaFunction), .Dst = CType(7, NiflySharp.Enums.AlphaFunction)}
        End Select
    End Function

    ''' <summary>Exact copy of the alpha state (blend-mode enum, the three blend fields, test, threshold), restored
    ''' WITHOUT the setters' re-classification. For callers that mutate alpha temporarily (gates) and must put the
    ''' material back exactly as loaded: going through AlphaBlendEnabled re-classifies the enum, and the enum is
    ''' what ResolveEngineAlpha reads.</summary>
    Public Structure AlphaStateSnapshot
        Public Mode As AlphaBlendModeType
        Public Enabled As Boolean
        Public Src As NiflySharp.Enums.AlphaFunction
        Public Dst As NiflySharp.Enums.AlphaFunction
        Public Test As Boolean
        Public TestRef As Byte
    End Structure

    ''' <summary>Las propiedades publicas que exponen cada campo de <see cref="AlphaStateSnapshot"/>
    ''' (campo del snapshot → propiedad del wrapper). ⛔ SEDE UNICA del "grupo alpha": la conversion de familia
    ''' (<see cref="ConvertidoA"/>) lo excluye de la copia por reflexion porque sus setters reclasifican entre si, y
    ''' lo transporta entero con <see cref="RestoreAlphaState"/>. Un gate por reflexion verifica que cubre
    ''' EXACTAMENTE los campos del snapshot.</summary>
    Public Shared ReadOnly AlphaStatePropertyNames As IReadOnlyDictionary(Of String, String) =
        New Dictionary(Of String, String)(StringComparer.Ordinal) From {
            {NameOf(AlphaStateSnapshot.Mode), NameOf(AlphaBlendMode)},
            {NameOf(AlphaStateSnapshot.Enabled), NameOf(AlphaBlendEnabled)},
            {NameOf(AlphaStateSnapshot.Src), NameOf(BlendFunctionSource)},
            {NameOf(AlphaStateSnapshot.Dst), NameOf(BlendFunctionDest)},
            {NameOf(AlphaStateSnapshot.Test), NameOf(AlphaTest)},
            {NameOf(AlphaStateSnapshot.TestRef), NameOf(AlphaTestRef)}}

    Public Function CaptureAlphaState() As AlphaStateSnapshot
        Return New AlphaStateSnapshot With {.Mode = Underlying_Material.AlphaBlendMode, .Enabled = _alphaBlendEnabled,
                                            .Src = _blendFunctionSource, .Dst = _blendFunctionDest,
                                            .Test = Underlying_Material.AlphaTest, .TestRef = Underlying_Material.AlphaTestRef}
    End Function

    Public Sub RestoreAlphaState(s As AlphaStateSnapshot)
        Underlying_Material.AlphaBlendMode = s.Mode
        _alphaBlendEnabled = s.Enabled
        _blendFunctionSource = s.Src
        _blendFunctionDest = s.Dst
        Underlying_Material.AlphaTest = s.Test
        Underlying_Material.AlphaTestRef = s.TestRef
    End Sub

    ''' <summary>THE MATERIAL OF THE BSEffectShaderProperty F4EE CREATES for an effect overlay whose material file does not load
    ''' (OverlayInterface.cpp:166-169 BSEffectShaderProperty::Create; LoadMaterialFile fails, so ApplyMaterialData is not called,
    ''' :177-179): the property's ctor 0x1421774D0 sets the shared default effect material [0x143E716B0] (SetMaterial(prop, mat, 0),
    ''' 0x1421774F8..4FF), built once by 0x142224CD0 with the ctor 0x1422242F0 over the base ctor 0x1421DE210 (D:\WinTmp\rc\re25\re.md 2;
    ''' the field census of both ctors: D:\WinTmp\rc\ola7h\r4\re\ctor_out.txt; layout f4se NiMaterials.h, BSShaderMaterial and
    ''' BSEffectShaderMaterial). Every member the two ctors write, as this class holds it:
    ''' <list type="bullet">
    ''' <item>UV offset 0 and scale 1 (+0x0C..0x28, 0x1421DE219..249);</item>
    ''' <item>falloff start / stop angle and opacity +0x38..0x44: 0 (0x14222430A..30E);</item>
    ''' <item>kBaseColor +0x48..0x54 = (1, 1, 1, 1) - its .a is the material alpha (0x142224312..319);</item>
    ''' <item>the textures +0x58..0x78 = the globals DiffuseMap [0x143D872B0], NormalMap, EyeCube, White, NormalMap (0x14222431D..3B4)
    ''' and their paths +0x88..0xA8 empty (0x1422243B8..403): empty paths here, which EngineDefaultTextureLaw.Fo4Effect resolves to the
    ''' ctor's defaults - the base is the default DiffuseMap, so TEXTURE (bit 2) is off and t0 is not bound (0x14217818A..1BE,
    ''' Fo4EffectTechnique.Technique);</item>
    ''' <item>soft depth +0x80 = 100 and base colour scale +0x84 = 1 (0x1422243BF..3C9); environment mask scale +0xB0 = 1, clamp +0xB4 = 3
    ''' (wrap S and T: TileU and TileV), lighting influence +0xB5 = 0xFF (1.0), env map min LOD +0xB6 = 0 (0x14222440B..41E).</item>
    ''' </list>
    ''' No file is applied (ArchivoFo4Aplicado False: the property keeps its ctor's flags, Fo4EffectTechnique.EngineFlags with overlay).
    ''' The alpha state is the clone's NiAlphaProperty, a copy of the host's (BSGeometry::CopyMembers 0x1416D4DB0, re24 addendum 1):
    ''' the NIF alpha of <paramref name="shap"/> in <paramref name="nif"/> (ApplyAlphaPropertyFromNif), which nothing else changes.</summary>
    Public Shared Function Fo4EngineDefaultEffectMaterial(shap As INiShape, nif As Nifcontent_Class_Manolo) As FO4UnifiedMaterial_Class
        Dim m As New FO4UnifiedMaterial_Class()
        m.ApplyAlphaPropertyFromNif(shap, nif)
        m.UOffset = 0.0F : m.VOffset = 0.0F : m.UScale = 1.0F : m.VScale = 1.0F
        m.FalloffStartAngle = 0.0F : m.FalloffStopAngle = 0.0F : m.FalloffStartOpacity = 0.0F : m.FalloffStopOpacity = 0.0F
        m.BaseColor = System.Drawing.Color.FromArgb(255, 255, 255, 255)
        m.Diffuse_or_Base_Texture = "" : m.GreyscaleTexture = "" : m.EnvmapTexture = "" : m.NormalTexture = "" : m.EnvmapMaskTexture = ""
        m.SoftDepth = 100.0F : m.BaseColorScale = 1.0F
        m.EnvironmentMappingMaskScale = 1.0F : m.TileU = True : m.TileV = True : m.LightingInfluence = 1.0F : m.EnvmapMinLOD = 0
        m.ClearDirty()
        Return m
    End Function

    ''' <summary>FO4 y el payload binario de un .bgsm/.bgem se aplico de verdad: es la condicion con la que el motor
    ''' deja que el archivo mande sobre el bloque inline (la misma que usa <see cref="ResolveEngineAlpha"/>). Function a
    ''' proposito: GetDifferences refleja propiedades.</summary>
    Public Function ArchivoFo4Aplicado() As Boolean
        Return _materialPayloadApplied AndAlso _nifIsFo4
    End Function

    ''' <summary>Ola 7h round 4e (re27 1): the applied file could not be read whole as MaterialLib reads it and was read as the engine
    ''' reads it (partial, the BSShaderData ctor's values beyond; or nothing, a 0-byte file the overlay loader applies): why, else
    ''' Nothing. Function a proposito: GetDifferences refleja propiedades.</summary>
    Public Function PayloadIlegibleParaElMotor() As String
        Return _payloadIlegible
    End Function

    ''' <summary>Ola 7h round 4e (re28 1): the JSON key whose value's type makes the game abort; the material holds the BSShaderData
    ''' ctor's values. Nothing otherwise. Function a proposito: GetDifferences refleja propiedades.</summary>
    Public Function ClaveQueCierraElJuego() As String
        Return _tipoIncorrecto
    End Function

    ''' <summary>Ola JSON (user decision 27-oct-2026): "key: what it held" when the game closes loading this material (the frame's
    ''' ERROR names it); Nothing otherwise. Function a proposito: GetDifferences refleja propiedades.</summary>
    Public Function CierreDelJuego() As String
        If _tipoIncorrecto Is Nothing Then Return Nothing
        Return $"{_tipoIncorrecto}: {_tipoIncorrectoValor}"
    End Function

    ''' <summary>Ola JSON (user decision 27-oct-2026): the applied JSON's texture paths longer than the 271 bytes the engine's texture
    ''' helper holds (0x142176C00, D:\WinTmp\rc\re30\re.md 4.1; the frame's WARNING). Empty otherwise.</summary>
    Public Function TexturasQueDesbordanElBuffer() As IReadOnlyList(Of String)
        Return If(_texturasDesbordadas, Array.Empty(Of String)())
    End Function

    ''' <summary>The colours of a material file as the engine holds them (MaterialFileReader.ColoresDelMotor).</summary>
    Friend Enum ColorDelArchivo
        Specular
        Emittance
        HairTint
        ''' <summary>The same field as HairTint (+0x1C0, SkinTintColor shares HairTintColor's storage); without a file float, SkinTintColor.</summary>
        SkinTint
        Base
    End Enum

    ''' <summary>THE ONE READER of a material colour for the render (ola JSON, closes re30 H4): the applied file's three floats as the
    ''' engine holds them (+0x0C / +0x1C / +0x1C0, outside [0, 1] too), else - no file, or an edit replaced it - the 8-bit channel / 255
    ''' (Shader_Base_Class.Color_to_Vector, what every consumer computed before). Function a proposito: GetDifferences refleja
    ''' propiedades.</summary>
    Friend Function ColorDelMotor(cual As ColorDelArchivo) As OpenTK.Mathematics.Vector3
        Dim f As MaterialFileReader.RgbDelMotor? = Nothing
        If _coloresArchivo IsNot Nothing Then
            Select Case cual
                Case ColorDelArchivo.Specular : f = _coloresArchivo.Specular
                Case ColorDelArchivo.Emittance : f = _coloresArchivo.Emittance
                Case ColorDelArchivo.HairTint, ColorDelArchivo.SkinTint : f = _coloresArchivo.HairTint
                Case ColorDelArchivo.Base : f = _coloresArchivo.Base
            End Select
        End If
#If DEBUG Then
        ' Ola JSON tester: the render reads the 8-bit channel (before this wave).
        If Fo4GBufferConstants.GateMutantOn("oj-color-empaquetado") Then f = Nothing
#End If
        If f.HasValue Then Return New OpenTK.Mathematics.Vector3(f.Value.R, f.Value.G, f.Value.B)
        Dim c As Color
        Select Case cual
            Case ColorDelArchivo.Specular : c = SpecularColor
            Case ColorDelArchivo.Emittance : c = EmittanceColor
            Case ColorDelArchivo.HairTint : c = HairTintColor
            Case ColorDelArchivo.SkinTint : c = SkinTintColor
            Case Else : c = BaseColor
        End Select
        Return Shader_Base_Class.Color_to_Vector(c)
    End Function

    ''' <summary>A colour assigned - an edit in the editor, or an override that replaces the material's (the F4EE overlay tint, an
    ''' NPC's skin tone or hair colour): the file's float no longer is the value (ColorDelMotor). Any assignment, whatever its 8-bit
    ''' value: no load path assigns a colour property (Deserialize takes MaterialLib's object whole).</summary>
    Private Sub SoltarColorDelArchivo(cual As ColorDelArchivo)
        Select Case cual
            Case ColorDelArchivo.Specular : SoltarFlotanteDeColor("SpecularColor")
            Case ColorDelArchivo.Emittance : SoltarFlotanteDeColor("EmittanceColor")
            Case ColorDelArchivo.HairTint, ColorDelArchivo.SkinTint : SoltarFlotanteDeColor("HairTintColor")
            Case ColorDelArchivo.Base : SoltarFlotanteDeColor("BaseColor")
        End Select
        If _coloresArchivo Is Nothing Then Return
        Select Case cual
            Case ColorDelArchivo.Specular : _coloresArchivo.Specular = Nothing
            Case ColorDelArchivo.Emittance : _coloresArchivo.Emittance = Nothing
            Case ColorDelArchivo.HairTint, ColorDelArchivo.SkinTint : _coloresArchivo.HairTint = Nothing
            Case ColorDelArchivo.Base : _coloresArchivo.Base = Nothing
        End Select
    End Sub

    ''' <summary>A MaterialLib colour field assigned (MaterialFileReader.CamposDeColor's name): a save writes its 8-bit channels, not the
    ''' file's floats.</summary>
    Private Sub SoltarFlotanteDeColor(nombre As String)
        _flotantesDeColor?.Remove(nombre)
    End Sub

    ''' <summary>Ola 7h round 4g (user decision for WM): the warning a save of this material gives - read partial, with the BSShaderData
    ''' ctor's values or from a JSON the engine aborts on, it is written as it was read (MaterialFileReader.AvisoAlGuardar); Nothing for
    ''' a full read. Function a proposito: GetDifferences refleja propiedades.</summary>
    Public Function AvisoAlGuardar(ruta As String) As String
        Return MaterialFileReader.AvisoAlGuardar(ruta, _payloadIlegible, _tipoIncorrecto)
    End Function

    ''' <summary>La shape NOMBRA un archivo de material que el motor aplicaria, pero la app no pudo leer su payload
    ''' (archivo vacio): el wrapper quedo con los defaults del tipo, NO con los datos del archivo.
    ''' Function a proposito: GetDifferences refleja propiedades.</summary>
    Public Function ArchivoNombradoIlegible() As Boolean
        Return _MaterialFileApplied AndAlso Not _materialPayloadApplied
    End Function

    ''' <summary>Does the engine route this material as a DECAL? The Decal byte of the material file sets the
    ''' property's decal bits 26/27 only when ApplyMaterialData runs with its 3rd argument False (Fallout4.exe
    ''' 1.11.240.0, 0x14216B12A..B156). LooksMenu overlays (F4EE OverlayInterface.cpp:171-172) and material swaps
    ''' (0x140256672) pass True, so their Decal is ignored. A Function on purpose (GetDifferences reflects
    ''' public properties).</summary>
    Public Function RendersAsDecal() As Boolean
        Return Underlying_Material.Decal AndAlso EngineAppliesDecalBits()
    End Function

    ''' <summary>Does the engine's applicator write the property's decal bits 26/27 from this material's Decal byte? Only when
    ''' ApplyMaterialData's 3rd argument is 0 (0x14216B12A..0x14216B156; 0x1421715FC / 0x142171671 pass it as the applicator's 5th
    ''' argument). A Function on purpose (GetDifferences reflects public properties).</summary>
    Public Function EngineAppliesDecalBits() As Boolean
        Return Not _applyArg3
    End Function

    Public Structure EngineAlphaState
        Public Blend As Boolean
        Public Src As NiflySharp.Enums.AlphaFunction
        Public Dst As NiflySharp.Enums.AlphaFunction
        Public Test As Boolean
        Public Threshold As Byte
        ''' <summary>The geometry has a NiAlphaProperty ([geom+0x130] non-null): the FO4 deferred technique reads it
        ''' (GetRenderPasses 0x14217A457, 0x14217A50C..0x14217A55E, 0x14217A83A).</summary>
        Public Present As Boolean
        ''' <summary>nif.xml AlphaFlags bit 15 "Editor Alpha Threshold". With a material file applied the engine writes it from
        ''' the file byte +0x8D (0x1421719CF..19EE): the BGSM reader stores bEnableEditorAlphaRef there (0x14216CE75, lighting
        ''' branch only); the file object's ctor leaves it 0 (0x14216A5D8), so a BGEM gives 0. Otherwise the NIF bit.</summary>
        Public EditorAlphaThreshold As Boolean
        ''' <summary>Ola 7h round 4g (reviewer r7h-08): the bits 10-14 the file's blend WORDS put on the property when the engine
        ''' rewrites it. ApplyMaterialData ORs the whole src word shifted by 1 (add cx, cx, 0x142171961) and the whole dst word shifted
        ''' by 5 (shl dx, 5, 0x14217197D) into the flags, masking before each only the bits it rewrites (0xFFE1 1-4, 0xFE1F 5-8), and
        ''' writes bits 0, 9 and 15 after (0x142171990..19EE): bits 10-14 end as the block's own OR src bits 9-13 OR dst bits 5-9. 0 in
        ''' every other state and for MaterialLib's five tuples (src, dst &lt;= 9).</summary>
        Public PairSpill As Integer

        ''' <summary>The property's flags word as the engine reads it (nif.xml AlphaFlags): bit 0 blend, bits 1-4 src, bits 5-8
        ''' dst, bit 9 test, bit 15 editor alpha threshold, and in bits 10-14 the file words' spill (PairSpill). The block's own bits
        ''' 10-14 are not part of the state: the engine keeps them (masks 0xFFE1/0xFE1F/0xFFFE/0xFDFF, 0x142171958..19A4) and a block
        ''' it creates starts at 0x00EC (ctor 0x142176880), so they are 0 there; a writer ORs the block's own ones in.</summary>
        Public Function NiFlags() As Integer
#If DEBUG Then
            ' Ola 7h tester round 4g (ShadowGate --ola7h-r4e S): the file words' spill is not put on the flags.
            If Fo4GBufferConstants.GateMutantOn("p7h-r4g-no-spill") Then
                Return If(Blend, 1, 0) Or ((CInt(Src) And &HF) << 1) Or ((CInt(Dst) And &HF) << 5) Or If(Test, &H200, 0) Or If(EditorAlphaThreshold, &H8000, 0)
            End If
#End If
            Return If(Blend, 1, 0) Or ((CInt(Src) And &HF) << 1) Or ((CInt(Dst) And &HF) << 5) Or If(Test, &H200, 0) Or
                   (PairSpill And &H7C00) Or If(EditorAlphaThreshold, &H8000, 0)
        End Function
    End Structure

    ''' <summary>The alpha state the ENGINE renders this material with. A Function (not a property) on purpose:
    ''' GetDifferences/IsDirty reflect public properties.
    ''' <para>FO4 with a material file applied (Fallout4.exe 1.11.240.0, ApplyMaterialData 0x1421715E0, alpha part
    ''' 0x1421718BD..19EE): blend = the file's blend byte, cleared when the 3rd argument is True on a BSLighting
    ''' material without Decal (0x1421718BD..18E6). Neither test nor blend: the NIF NiAlphaProperty survives intact
    ''' when its blend bit is set (0x1421718F5..1902), else it is detached and the shape is opaque (0x142171908..1916).
    ''' Otherwise the property is rewritten from the file: src/dst words, bit0 = blend, bit9 = AlphaTest,
    ''' threshold = AlphaTestRef (0x142171954..19CC). The material Alpha is not read here.</para>
    ''' <para>Everything else (SSE, FO4 NIF-inline shader, no payload): the NIF state the fields already hold.</para></summary>
    Public Function ResolveEngineAlpha() As EngineAlphaState
        Return EngineFaceGenAlphaWriter(FaceGenAlphaWriterApplies(), ResolveEngineAlphaFromMaterial())
    End Function

    ''' <summary>The engine's head alpha writer runs on this shape: FO4 NIF, BSLighting material and
    ''' <see cref="NpcDiffuseAlphaTest"/> = True (face head part of an NPC with ACBS Diffuse Alpha Test). See
    ''' EngineFaceGenAlphaWriter. A Function on purpose (GetDifferences reflects public properties).</summary>
    Public Function FaceGenAlphaWriterApplies() As Boolean
        Return _nifIsFo4 AndAlso NpcDiffuseAlphaTest.GetValueOrDefault() AndAlso TypeOf Underlying_Material Is BGSM
    End Function

    ''' <summary>THE HEAD ALPHA WRITER (Fallout4.exe 1.11.240, per-geometry head pass 0x1406EEA90): when it runs it allocates a
    ''' NEW NiAlphaProperty (inline ctor 0x1406EEC23..C55: flags 0x00EC, threshold 0), sets flags = (flags And 0xFEED) Or
    ''' 0x02EC (0x1406EEC5A..C75) and attaches it (0x1406EEC7D), replacing whatever the material application left. Pure, so
    ''' the gates call it without a NIF.</summary>
    Public Shared Function EngineFaceGenAlphaWriter(applies As Boolean, materialState As EngineAlphaState) As EngineAlphaState
        If Not applies Then Return materialState
        Return New EngineAlphaState With {.Blend = False, .Src = NiflySharp.Enums.AlphaFunction.SRC_ALPHA,
                                          .Dst = NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA, .Test = True, .Threshold = 0,
                                          .Present = True, .EditorAlphaThreshold = False}
    End Function

    ''' <summary>The alpha state the material application leaves (ApplyMaterialData; see ResolveEngineAlpha).</summary>
    Private Function ResolveEngineAlphaFromMaterial() As EngineAlphaState
        Return EngineAlphaLaw(_materialPayloadApplied AndAlso _nifIsFo4, Underlying_Material.AlphaBlendMode,
                              TypeOf Underlying_Material Is BGSM, Underlying_Material.Decal, _applyArg3,
                              Underlying_Material.AlphaTest, Underlying_Material.AlphaTestRef,
                              _nifAlphaPresent, _nifAlphaFlags, _nifAlphaThreshold,
                              New EngineAlphaState With {.Blend = _alphaBlendEnabled, .Src = _blendFunctionSource, .Dst = _blendFunctionDest,
                                                         .Test = Underlying_Material.AlphaTest, .Threshold = Underlying_Material.AlphaTestRef,
                                                         .Present = _nifAlphaPresent OrElse _alphaBlendEnabled OrElse Underlying_Material.AlphaTest,
                                                         .EditorAlphaThreshold = (_nifAlphaFlags And &H8000US) <> 0},
                              If(_fileBlendRaw IsNot Nothing AndAlso Underlying_Material.AlphaBlendMode = AlphaBlendModeType.Unknown, _fileBlendRaw.Blend, CType(Nothing, MaterialFileBlend?)),
                              TypeOf Underlying_Material Is BGSM AndAlso DirectCast(Underlying_Material, BGSM).EnableEditorAlphaRef)
    End Function

    ''' <summary>THE CONSTANTS A FO4 EFFECT MATERIAL GIVES ITS PIXEL SHADER (SetupMaterial of BSEffectShaderMaterial).
    ''' <list type="bullet">
    ''' <item>cb1[0].rgb = powf(BaseColor.rgb * BaseColorScale, 2.2); with greyscale-to-palette colour
    ''' powf(BaseColor.rgb, 2.2) and BaseColorScale goes to cb1[1].x instead (0x142225A18 test, 0x142225A6A..A9C
    ''' multiply by +0x84, 0x142225AA8..B11 powf 2.2 @0x14247D3B8, 0x142225A25..A4A palette branch).</item>
    ''' <item>LightingInfluence travels as a BYTE: (int)trunc(LI * 255) stored in a byte (0x142171806), read back as
    ''' byte / 255 (0x142225B2E..B4B).</item>
    ''' <item>The LIGHTING technique bit needs EffectLighting AND that byte &gt; 0 (0x1421784B5, 0x1421775CD..609).</item>
    ''' </list></summary>
    Public Shared Function EngineEffectConstants(baseColor As Color, baseColorScale As Single, paletteColor As Boolean,
                                                 lightingInfluence As Single, effectLighting As Boolean) As (BaseColorLinear As OpenTK.Mathematics.Vector3, InfluenceByte As Integer, LightingTechnique As Boolean)
        Return EngineEffectConstants(New OpenTK.Mathematics.Vector3(baseColor.R / 255.0F, baseColor.G / 255.0F, baseColor.B / 255.0F), baseColorScale,
                                     paletteColor, lightingInfluence, effectLighting)
    End Function

    ''' <summary>EngineEffectConstants on the base colour as the engine stores it (+0x48..0x50, floats): the file's 8-bit colour / 255, or
    ''' a colour controller's value at rest (C10).</summary>
    Public Shared Function EngineEffectConstants(baseColor As OpenTK.Mathematics.Vector3, baseColorScale As Single, paletteColor As Boolean,
                                                 lightingInfluence As Single, effectLighting As Boolean) As (BaseColorLinear As OpenTK.Mathematics.Vector3, InfluenceByte As Integer, LightingTechnique As Boolean)
        Dim rgb = baseColor
        If Not paletteColor Then rgb *= baseColorScale
        Dim lin As New OpenTK.Mathematics.Vector3(Shader_Base_Class.EnginePowGamma(rgb.X), Shader_Base_Class.EnginePowGamma(rgb.Y),
                                                  Shader_Base_Class.EnginePowGamma(rgb.Z))
        Dim liByte = LightingInfluenceByte(lightingInfluence)
        Return (lin, liByte, effectLighting AndAlso liByte > 0)
    End Function

    ''' <summary>THE LIGHTING-INFLUENCE BYTE, the one seat of both games: the material's float to the byte the engine keeps, (int)trunc(LI x 255)
    ''' stored in a byte (Fallout 4 0x142171806; Skyrim SE's material +0x81 the same byte, SseEffectConstants.InfluenceByte adds its loader's
    ''' 0 -&gt; 255, 0x14152952D). Fallout4.exe: 0x142171806 mulss [255.0] -&gt; 0x142171825 cvttss2si -&gt; 0x142171839 mov byte: NaN or
    ''' out of range keep the low byte of the integer indefinite, 0 (gd-12 §9, J: this copy had no guard and threw OverflowException
    ''' there; the one seat EngineX86 gives the engine's byte).</summary>
    Friend Shared Function LightingInfluenceByte(lightingInfluence As Single) As Integer
        Return EngineX86.Cvttss2si(lightingInfluence * 255.0F) And &HFF
    End Function

    ''' <summary>The pure law behind ResolveEngineAlpha (one place, testable without a NIF: Tools\ParityGate
    ''' `alpha-engine-law`). <paramref name="fo4MaterialApplied"/> = a material file payload was applied on a FO4 NIF;
    ''' otherwise <paramref name="nifState"/> (the NIF's own alpha state) is returned unchanged.</summary>
    Public Shared Function EngineAlphaLaw(fo4MaterialApplied As Boolean, fileMode As AlphaBlendModeType, isBgsm As Boolean,
                                          decal As Boolean, applyArg3 As Boolean, fileTest As Boolean, fileTestRef As Byte,
                                          nifPresent As Boolean, nifFlags As UShort, nifThreshold As Byte,
                                          nifState As EngineAlphaState,
                                          Optional fileRaw As MaterialFileBlend? = Nothing,
                                          Optional fileEditorAlphaRef As Boolean = False) As EngineAlphaState
        If Not fo4MaterialApplied Then Return nifState
        ' The file's (blend, src, dst): its raw bytes when MaterialLib could not represent them, else the enum's tuple.
        Dim f = If(fileRaw.HasValue, fileRaw.Value, MaterialFileBlendTuple(fileMode))
        ' 0x1421718BD..18E6: blend = file byte0, cleared for arg3 on a BSLighting material without Decal.
        Dim blend = f.Byte0 AndAlso Not (applyArg3 AndAlso isBgsm AndAlso Not decal)
        If Not fileTest AndAlso Not blend Then
            ' 0x1421718F5..1902: a NIF property with its blend bit set survives intact.
            If nifPresent AndAlso (nifFlags And 1US) <> 0 Then
                ' NiAlphaProperty flags: bit0 blend, bits1-4 src, bits5-8 dst, bit9 test (nif.xml AlphaFlags).
                Return New EngineAlphaState With {
                    .Blend = True,
                    .Src = CType((nifFlags >> 1) And &HFUS, NiflySharp.Enums.AlphaFunction),
                    .Dst = CType((nifFlags >> 5) And &HFUS, NiflySharp.Enums.AlphaFunction),
                    .Test = (nifFlags And &H200US) <> 0,
                    .Threshold = nifThreshold, .Present = True,
                    .EditorAlphaThreshold = (nifFlags And &H8000US) <> 0}
            End If
            ' 0x142171908..1916: detached -> opaque.
            Return New EngineAlphaState With {.Blend = False, .Src = f.Src, .Dst = f.Dst, .Test = False, .Threshold = 0, .Present = False}
        End If
        ' 0x142171954..19CC: rewritten from the file (taken, or created when the NIF had none: Tools/re-docs/
        ' FIX_DESIGN_OVERLAYS_COLOR_2026-09-30.md 3).
        ' 0x1421719CF..19EE: bit 15 from the file byte +0x8D (BGSM bEnableEditorAlphaRef; 0 for a BGEM).
        ' 0x142171954..19EE: the whole src / dst words ORed in, bits 10-14 of them stay (EngineAlphaState.PairSpill).
        Return New EngineAlphaState With {.Blend = blend, .Src = f.Src, .Dst = f.Dst, .Test = fileTest, .Threshold = fileTestRef, .Present = True,
                                          .EditorAlphaThreshold = fileEditorAlphaRef,
                                          .PairSpill = ((CInt(f.Src) << 1) Or (CInt(f.Dst) << 5)) And &H7C00}
    End Function

    ' P4 — Flags shader SIEMPRE game-aware. HasFlagSF1/SF2 y SetFlagSF1/SF2 (NiflySharp, ShaderHelper)
    ' YA hacen el branch por shad.Type, pero castean el valor que se les pasa al enum del juego en uso;
    ' pasar un Fallout4ShaderPropertyFlags* incondicional escribe/lee el BIT correcto solo si SK comparte
    ' esa posición de bit. Estos helpers devuelven, para el shader dado, el valor del flag correcto por
    ' juego (o 0 = no-op cuando el flag NO existe en SK; verificado contra los enums generados
    ' Bitflags.SkyrimShaderPropertyFlags{1,2}.g.cs y Fallout4ShaderPropertyFlags{1,2}.g.cs).
    Private Shared Function IsSkShader(shad As INiShader) As Boolean
        Return shad IsNot Nothing AndAlso shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.SK
    End Function

    ''' <summary>`shad.Type` NO se serializa: es propiedad escrita a mano (`BSShaderProperty.cs:9`),
    ''' default `None`, y la puebla `BeforeSync` como EFECTO SECUNDARIO de sincronizar contra un stream.
    ''' Un bloque recién construido o pasado por `Clone()` la trae en `None`.
    ''' <para>`Clone()` la PIERDE: el generador copia sólo sus `_fields` y deja el estado a mano al
    ''' hook `partial void CopyFromExtra`, que NADIE implementó (0 implementaciones en todo NiflySharp).
    ''' Regresión de upstream `f1f3404` "Replace runtime reflection deep copying with generated clone
    ''' logic" — antes la reflexión copiaba `Type` sola.</para>
    ''' <para>Con `Type = None` los `switch` de `ShaderHelper` caen a `_ =&gt; false` (NO tiran excepción:
    ''' devuelven "todo apagado", que es plausible y por eso el fallo es mudo). MEDIDO con
    ''' `Tools\SkFlagAxisProbe --clone` sobre la cabeza vanilla SSE: el material derivado del clon
    ''' pierde 8 campos vs el del original — `CastShadows`, `ZBufferWrite`, `ZBufferTest`,
    ''' `SpecularEnabled`, `ModelSpaceNormals`, `SubsurfaceLighting`, **`Facegen`** y el `_sk` de
    ''' `LightingTexture`. Con este backfill: 8 → 0.</para>
    ''' <para>La escalera es la MISMA que aplican los dos <c>Save_To_Shader</c> de esta clase, y es
    ''' byte-idéntica a la de <c>BSLightingShaderProperty.BeforeSync</c> (NiflySharp). El LECTOR tiene que
    ''' protegerse igual que el ESCRITOR. NO reemplazar por el juego de `Config_App`: el eje
    ''' es el vocabulario de flags del BLOQUE, y un NIF puede traer bloques de shader distintos.</para>
    ''' <para>No-op para todo shader leído de disco (`BeforeSync` ya le puso el `Type`): medido en
    ''' stream 83 → SK, 100 → SK, 130 → FO4.</para></summary>
    Friend Shared Sub EnsureShaderGameType(shad As INiShader, Nif As Nifcontent_Class_Manolo)
        If shad Is Nothing OrElse Nif Is Nothing Then Exit Sub
        If shad.Type <> NiflySharp.Helpers.ShaderHelper.ShaderGameType.None Then Exit Sub
        Dim streamVer = Nif.Header.Version.StreamVersion
        If streamVer = 155 Then
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.FO76SF
        ElseIf streamVer >= 130 Then
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.FO4
        Else
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.SK
        End If
    End Sub

#If DEBUG Then
    ''' <summary>Lee el bit Cast_Shadows de SF1 de un shader, con el vocabulario del juego que
    ''' corresponda. Existe como punto de entrada para que el gate `castshadows-bgem` pruebe la FUNCION
    ''' REAL en vez de una maqueta: es la misma que usan Create_From_Shader y Deserialize.</summary>
    Public Shared Function LeerCastShadowsDeShader(shad As INiShader) As Boolean
        If shad Is Nothing Then Return False
        Return ShaderHelper.HasFlagSF1(shad, CastShadowsFlagValue(shad))
    End Function
#End If

    ''' <summary>Escribe ese mismo bit. El parametro `fo4` elige el vocabulario cuando el shader recien
    ''' creado todavia no lo declara.</summary>
    Public Shared Sub EscribirCastShadowsEnShader(shad As INiShader, valor As Boolean, fo4 As Boolean)
        If shad Is Nothing Then Return
        ShaderHelper.SetFlagSF1(shad, If(fo4,
            CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Cast_Shadows),
            CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.Cast_Shadows)), valor)
    End Sub

    Private Shared Function CastShadowsFlagValue(shad As INiShader) As UInteger
        ' SK Cast_Shadows (1<<9) == FO4 Cast_Shadows (1<<9).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.Cast_Shadows),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Cast_Shadows))
    End Function

    Private Shared Function HideSecretFlagValue(shad As INiShader) As UInteger
        ' SK Localmap_Hide_Secret (1<<20) == FO4 Localmap_Hide_Secret (1<<20).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.Localmap_Hide_Secret),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Localmap_Hide_Secret))
    End Function

    Private Shared Function DecalFlagValue(shad As INiShader) As UInteger
        ' SK Decal (1<<26) == FO4 Decal (1<<26).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.Decal),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Decal))
    End Function

    Private Shared Function ZBufferTestFlagValue(shad As INiShader) As UInteger
        ' SK ZBuffer_Test (1<<31) == FO4 ZBuffer_Test (1<<31).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.ZBuffer_Test),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.ZBuffer_Test))
    End Function

    Private Shared Function RefractionFlagValue(shad As INiShader) As UInteger
        ' SK Refraction (1<<15) == FO4 Refraction (1<<15).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.Refraction),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Refraction))
    End Function

    Private Shared Function SoftEffectFlagValue(shad As INiShader) As UInteger
        ' SK Soft_Effect (1<<30) == FO4 Soft_Effect (1<<30).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.Soft_Effect),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Soft_Effect))
    End Function

    Private Shared Function EyeEnvironmentMappingFlagValue(shad As INiShader) As UInteger
        ' SK Eye_Environment_Mapping (1<<17) == FO4 Eye_Environment_Mapping (1<<17).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags1.Eye_Environment_Mapping),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Eye_Environment_Mapping))
    End Function

    Private Shared Function HairFlagValue(shad As INiShader) As UInteger
        ' FO4-only: Fallout4ShaderPropertyFlags1.Hair (1<<18). SK bit 1<<18 = Hair_Soft_Lighting
        ' (distinto significado), por eso en SK es no-op (0).
        Return If(IsSkShader(shad), 0UI, CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Hair))
    End Function

    Private Shared Function SkinTintFlagValue(shad As INiShader) As UInteger
        ' FO4-only: Fallout4ShaderPropertyFlags1.Skin_Tint (1<<21).
        ' El 0 en SK NO es porque el bit no exista ni signifique otra cosa: SK 1<<21 es
        ' FaceGen_RGB_Tint, que es el equivalente exacto. Es porque en SK ese bit lo maneja el bloque
        ' tipo→flag de EscribirTipoEnBloque, que al guardar sin cambiar el tipo no apaga nada. Un
        ' SetFlagSF1 con Mat.SkinTint=False lo APAGARÍA en cada guardado. No-op acá ⇒ SSE queda
        ' byte-idéntico por construcción; al CAMBIAR el tipo lo apaga DejarSoloLaMarcaDelTipo.
        Return If(IsSkShader(shad), 0UI, CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Skin_Tint))
    End Function

    Private Shared Function FacegenFlagValue(shad As INiShader) As UInteger
        ' FO4-only: Fallout4ShaderPropertyFlags1.Face (1<<10). Mismo criterio que SkinTintFlagValue:
        ' SK 1<<10 es Facegen_Detail_Map (el equivalente), pero allá lo asserta el bloque tipo→flag.
        Return If(IsSkShader(shad), 0UI, CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Face))
    End Function

    Private Shared Function ZBufferWriteFlagValue(shad As INiShader) As UInteger
        ' SK ZBuffer_Write (1<<0) == FO4 ZBuffer_Write (1<<0).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags2.ZBuffer_Write),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags2.ZBuffer_Write))
    End Function

    Private Shared Function NoFadeFlagValue(shad As INiShader) As UInteger
        ' SK No_Fade (1<<3) == FO4 No_Fade (1<<3).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags2.No_Fade),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags2.No_Fade))
    End Function

    Private Shared Function AnisotropicLightingFlagValue(shad As INiShader) As UInteger
        ' SK Anisotropic_Lighting (1<<21) == FO4 Anisotropic_Lighting (1<<21).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags2.Anisotropic_Lighting),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Anisotropic_Lighting))
    End Function

    Private Shared Function WeaponBloodFlagValue(shad As INiShader) As UInteger
        ' SK Weapon_Blood (1<<17) == FO4 Weapon_Blood (1<<17).
        Return If(IsSkShader(shad),
                  CUInt(NiflySharp.Enums.SkyrimShaderPropertyFlags2.Weapon_Blood),
                  CUInt(NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Weapon_Blood))
    End Function

    Private Sub RecomputeAlphaBlendModeFromFields()
        Underlying_Material.AlphaBlendMode = ClassifyTuple(_alphaBlendEnabled, _blendFunctionSource, _blendFunctionDest)
    End Sub

    Private Sub WriteBlendFlagsToAlphaProperty(alp As NiAlphaProperty)
        alp.Flags.AlphaBlend = _alphaBlendEnabled
        alp.Flags.SourceBlendMode = _blendFunctionSource
        alp.Flags.DestinationBlendMode = _blendFunctionDest
    End Sub

    ''' <summary>El material pide un NiAlphaProperty (blend o test). ⛔ SEDE UNICA: es la condicion con la que
    ''' <see cref="WriteAlphaPropertyToShape"/> crea/conserva o borra el bloque FUERA de una transcripcion, y la que usa la
    ''' conversion de familia de shader para decidir si borra el alpha antes del escritor. En una transcripcion con archivo FO4
    ''' aplicado manda el estado del motor (<see cref="ResolveEngineAlpha"/>().Present), no esta funcion. Function a proposito:
    ''' GetDifferences refleja propiedades.</summary>
    Public Function NecesitaBloqueAlpha() As Boolean
        Return _alphaBlendEnabled OrElse Underlying_Material.AlphaTest
    End Function

    Friend Sub WriteAlphaPropertyToShape(shap As INiShape, Nif As Nifcontent_Class_Manolo, Optional transcription As Boolean = False)
        ' TRANSCRIPCION (bake / export: el NIF pierde el link al archivo de material). Desde ahi el motor lee SOLO este bloque,
        ' asi que lleva el estado que el motor resuelve al aplicar el archivo (ResolveEngineAlpha, 0x1421718BD..19EE), no los
        ' campos del editor: con un .bgsm (0,6,7) los campos guardan el blend del NIF y con un MSWP (arg3) no apagan el blend;
        ' el horneado quedaba con blend y sin decal, que el motor no dibuja (medido en vivo 6-oct-2026). Bits 10-14 del bloque
        ' se conservan como hace el motor (0x142171958..19A4). Sin bloque en el shape fuente decide `creation`.
        ' Sin bloque en el shape fuente, el bloque es el que crea el motor: ApplyMaterialData (ctor 0x142176880 +
        ' 0x142171954..19EE) o el escritor de la cabeza (0x1406EEA90), los dos dentro de ResolveEngineAlpha.
        If transcription AndAlso (ArchivoFo4Aplicado() OrElse FaceGenAlphaWriterApplies()) Then
            Dim motor = ResolveEngineAlpha()
            If shap.AlphaPropertyRef IsNot Nothing AndAlso shap.AlphaPropertyRef.Index <> -1 Then
                If Not motor.Present Then
                    Nif.RemoveBlock(shap.AlphaPropertyRef.Index)
                    Return
                End If
                Dim alpMotor = CType(Nif.Blocks(shap.AlphaPropertyRef.Index), NiAlphaProperty)
                ' ApplyMaterialData keeps bits 10-14 of the block it rewrites (0x142171958..19A4); the head writer attaches a NEW
                ' block (0x1406EEC23..C7D), so nothing of the old one survives.
                Dim kept As UShort = If(FaceGenAlphaWriterApplies(), 0US, CUShort(alpMotor.Flags.Value And &H7C00US))
                alpMotor.Flags.Value = CUShort(kept Or CUShort(motor.NiFlags()))
                alpMotor.Threshold = motor.Threshold
                Return
            End If
            ' The engine creates the block (ctor 0x142176880 / inline 0x1406EEC23: 0x00EC, threshold 0) and rewrites it, so bits
            ' 10-14 end at 0: the block is NiFlags() and the resolved threshold.
            If Not motor.Present Then Return
            Dim alpNuevo = EngineAlphaProperty.NewBlock(isSse:=False)
            shap.AlphaPropertyRef = New NiBlockRef(Of NiAlphaProperty) With {.Index = Nif.AddBlock(alpNuevo)}
            alpNuevo.Flags.Value = CUShort(motor.NiFlags())
            alpNuevo.Threshold = motor.Threshold
            Return
        End If
        Dim needAlphaProperty = NecesitaBloqueAlpha()
        If needAlphaProperty Then
            If IsNothing(shap.AlphaPropertyRef) OrElse shap.AlphaPropertyRef.Index = -1 Then
                ' (El viejo veto de DiMA ya no existe: su causa era el alfa del MNAM del TXST adoptado por la cara, que el
                ' motor nunca aplica. Una transcripcion FO4 con archivo o con el escritor de la cabeza no llega aca.)
                ' A new block: the engine's constructor of the NIF's game (EngineAlphaProperty, S6 F4 / P-S6-2: Skyrim SE's with the
                ' test function GREATER, Fallout 4's ALWAYS). The material's state is then written over it, as over a block the shape
                ' already had. (The old "CK rule" - 0x00EC + test, threshold 0 on every FO4 save - was the head writer 0x1406EEA90 / CK
                ' 0x140ED9C3A, modelled in ResolveEngineAlpha, not a save rule.)
                Dim nuevo = EngineAlphaProperty.NewBlockFor(Nif)
                shap.AlphaPropertyRef = New NiBlockRef(Of NiAlphaProperty) With {.Index = Nif.AddBlock(nuevo)}
            End If
            Dim alp = CType(Nif.Blocks(shap.AlphaPropertyRef.Index), NiAlphaProperty)
            alp.Flags.AlphaTest = Underlying_Material.AlphaTest
            alp.Threshold = Underlying_Material.AlphaTestRef
            WriteBlendFlagsToAlphaProperty(alp)
        Else
            ' E1 (23-dic): con un archivo FO4 que no pide blend ni test el motor conserva el bloque del NIF que mezcla (0x1421718F5..1902), y la vista lo
            ' dibuja asi (EngineAlphaLaw): ese bloque no se borra. Una transcripcion con archivo ya salio arriba.
            Dim conserva = ArchivoFo4Aplicado() AndAlso ResolveEngineAlpha().Present
#If DEBUG Then
            ' WmMismaEscenaGate --mode editor-errors [e1 save]: the block the game keeps is dropped by a save with nothing edited.
            If Fo4GBufferConstants.GateMutantOn("ed10-alpha-block-dropped") Then conserva = False
#End If
            If conserva Then Return
            If shap.AlphaPropertyRef IsNot Nothing AndAlso shap.AlphaPropertyRef.Index <> -1 Then
                Nif.RemoveBlock(shap.AlphaPropertyRef.Index)
            End If
        End If
    End Sub
    ''' <summary>E6, E7 (23-dic): una propiedad de transparencia editada (<see cref="AlphaStatePropertyNames"/>) con un archivo FO4 aplicado va al
    ''' bloque del NIF en el acto. El archivo no puede llevar todo ese estado y, cuando no pide nada, el motor dibuja el bloque
    ''' (<see cref="EngineAlphaLaw"/>): sin escribirlo la vista seguia igual y la relectura de «Mat Save» deshacia la edicion.
    ''' <para>Escribe SOLO el campo editado (AlphaBlendMode, los tres del blend): los demas campos del material pueden no ser los del bloque que el
    ''' motor conserva. El bloque no se borra aca - lo hace el guardado si nadie lo pide -, asi que la edicion se puede deshacer
    ''' (Nifcontent_Class_Manolo.ReponerAlpha). Sin archivo aplicado los campos SON el estado y no hay nada que escribir antes del guardado.</para></summary>
    Public Sub EscribirAlphaEditada(propiedad As String, shap As INiShape, Nif As Nifcontent_Class_Manolo)
        If shap Is Nothing OrElse Not ArchivoFo4Aplicado() Then Return
        Dim alp = Nif.GetBlock(Of NiAlphaProperty)(shap.AlphaPropertyRef)
        If alp Is Nothing Then
            If Not NecesitaBloqueAlpha() Then Return
            alp = EngineAlphaProperty.NewBlockFor(Nif)
            shap.AlphaPropertyRef = New NiBlockRef(Of NiAlphaProperty) With {.Index = Nif.AddBlock(alp)}
        End If
        Select Case propiedad
            Case NameOf(AlphaBlendMode) : WriteBlendFlagsToAlphaProperty(alp)
            Case NameOf(AlphaBlendEnabled) : alp.Flags.AlphaBlend = _alphaBlendEnabled
            Case NameOf(BlendFunctionSource) : alp.Flags.SourceBlendMode = _blendFunctionSource
            Case NameOf(BlendFunctionDest) : alp.Flags.DestinationBlendMode = _blendFunctionDest
            Case NameOf(AlphaTest) : alp.Flags.AlphaTest = Underlying_Material.AlphaTest
            Case NameOf(AlphaTestRef) : alp.Threshold = Underlying_Material.AlphaTestRef
            Case Else : Throw New ArgumentException($"{propiedad} is not an alpha property of the material.", NameOf(propiedad))
        End Select
#If DEBUG Then
        ' WmMismaEscenaGate --mode editor-errors [e1 threshold]: the blend fields too, which are not the ones of the block the game keeps.
        If Fo4GBufferConstants.GateMutantOn("ed10-alpha-all-fields") Then WriteBlendFlagsToAlphaProperty(alp)
#End If
        CopiarAlphaDelNif(alp)
    End Sub

    ''' <summary>La copia del NiAlphaProperty del NIF que lee ResolveEngineAlpha (el motor conserva el bloque cuando el BGSM no pide ni blend ni test:
    ''' Fallout4.exe 0x1421718F5..1902).</summary>
    Private Sub CopiarAlphaDelNif(alp As NiAlphaProperty)
        _nifAlphaPresent = alp IsNot Nothing
        _nifAlphaFlags = If(alp Is Nothing, 0US, alp.Flags.Value)
        _nifAlphaThreshold = If(alp Is Nothing, CByte(0), alp.Threshold)
    End Sub

    ''' <summary>THE CLEAN STATE EVERY FILL STARTS FROM (pre-S7, 7-dic): every instance field of the class back to a new instance's value (its
    ''' initializer), ONE list - the census of the class's instance fields (DeclaredOnly), but for <see cref="Underlying_Material"/>, which
    ''' every fill replaces and which the no-apply path of the byte Deserialize keeps as the wrapper's type on purpose (an empty payload over a
    ''' wrapper the caller made BGSM). The three fills - the two <c>Create_From_Shader</c> and the byte Deserialize (the other two overloads go
    ''' through it) - call it first and then write their own, so an instance refilled keeps nothing of a previous fill: a material from a NIF
    ''' block, a material file, a UI / bake mark of the material before (<see cref="_ultimoAjusteDeTipo"/>, <see cref="_wetnessAsBaked"/>) and its
    ''' caches (the resolved wetness, the engine root).
    ''' <para>The defect it closes: Wardrobe Manager's <c>Revisa_Material</c> reused ONE instance across the shapes; on Skyrim SE a lighting shape
    ''' (barrel01, glossiness 80) left <c>_NifGlossiness = 80</c> and the next shape, an effect shader, was rebuilt with it, so the live material
    ''' (1, the default) never matched: "Must save materials modification in GTaken first" and no save (WmMismaEscenaGate --ola7g --sse
    ''' [c1 particles save], red since ola 7g). ParityGate <c>material-shader-reuse</c> holds it: [mat-clean-census] (every field but the
    ''' material reset to a new instance's value: a field added to the class and left out of this list is red) and [mat-reuse] (the fills and
    ''' their reuse, Deserialize included). Friend for that gate.</para></summary>
    Friend Sub EstadoLimpio()
#If DEBUG Then
        ' ParityGate material-shader-reuse [mat-reuse] / [mat-clean-census]: the state of the previous fill kept (the defect).
        If Fo4GBufferConstants.GateMutantOn("material-fill-state-kept") Then Return
#End If
        _cleanSnapshot = Nothing
        _ultimoAjusteDeTipo = Nothing
        _NifShaderType = NiflySharp.Enums.BSLightingShaderType.Default
        _NifEyeEnvironmentMapping = False
        _MaterialFileApplied = False
        _EnvmapMaskPath = ""
        _slot2OfSkyrim = False
        _skinTintAlpha = 1.0F
        _NifGlossiness = 1.0F
        _NifGlossinessFromShader = False
        _alphaBlendEnabled = False
        _blendFunctionSource = NiflySharp.Enums.AlphaFunction.SRC_ALPHA
        _blendFunctionDest = NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA
        _suppressAutoPromotion = False
        _nifAlphaPresent = False
        _nifAlphaFlags = 0
        _nifAlphaThreshold = 0
        _materialPayloadApplied = False
        _payloadIlegible = Nothing
        _tipoIncorrecto = Nothing
        _fileBlendRaw = Nothing
        _tipoIncorrectoValor = Nothing
        _texturasDesbordadas = Nothing
        _coloresArchivo = Nothing
        _flotantesDeColor = Nothing
        _rutasDelJson = False
        _nifIsFo4 = False
        _applyArg3 = False
        _castShadowsDelNif = False
        _resolvedWetnessCache = Nothing
        _resolvedWetnessRaw = Nothing
        _resolvedWetnessRootPath = Nothing
        _resolvedWetnessFacegen = False
        _resolvedWetnessSkinTint = False
        _resolvedWetnessValid = False
        _wetnessAsBaked = False
        _engineRootName = Nothing
        _engineRootBytes = Nothing
        _engineRootWetness = Nothing
        ' the caller's annotations of the material (auto-properties: their fields are instance state too); NpcMaterialResolver sets them
        ' AFTER the fill, so a fill starts them from a new instance's value
        NpcDiffuseAlphaTest = Nothing
        ComposeDeCaraSinBase = False
        TintColorScale = 1.0F
        SkinTintFromOverride = False
    End Sub

    Public Sub Create_From_Shader(Nif As Nifcontent_Class_Manolo, shap As INiShape, shad As BSLightingShaderProperty)
        If Nif.Valid = False Then Exit Sub
        EnsureShaderGameType(shad, Nif)
        EstadoLimpio()

        Dim mat As BGSM

        If Not IsNothing(shad) Then

            mat = New BGSM With {
                .TwoSided = shad.DoubleSided,
                .UOffset = shad.UVOffset.U,
                .VOffset = shad.UVOffset.V,
                .UScale = shad.UVScale.U,
                .VScale = shad.UVScale.V,
                .EmitEnabled = shad.Emissive,
                .EmittanceColor = NifColor4ToMaterialRgb(shad.EmissiveColor),
                .EmittanceMult = shad.EmissiveMultiple,
                .Alpha = shad.Alpha,
                .EnvironmentMapping = shad.HasEnvironmentMapping,
                .EnvironmentMappingMaskScale = If(shad.IsTypeEyeEnvironmentMap, shad.EyeCubemapScale, shad.EnvironmentMapScale),
                .ModelSpaceNormals = shad.ModelSpace,
                .Facegen = If(IsSkShader(shad), shad.IsTypeFaceTint, (shad.ShaderFlags_F4SPF1 And NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Face) <> 0),
                .Hair = If(IsSkShader(shad), shad.IsTypeHairTint, (shad.ShaderFlags_F4SPF1 And NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Hair) <> 0),
                .SkinTint = If(IsSkShader(shad), shad.IsTypeSkinTint, (shad.ShaderFlags_F4SPF1 And NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Skin_Tint) <> 0),
                .BackLighting = If(IsSkShader(shad), shad.HasBacklight, Fo4NifBacklightPower(shad) > 0.0F),
                .BackLightPower = If(IsSkShader(shad), shad.BacklightPower, Fo4NifBacklightPower(shad)),
                .SpecularEnabled = shad.HasSpecular,
                .SpecularColor = NifColor3ToMaterialRgb(shad.SpecularColor),
                .SpecularMult = shad.SpecularStrength,
                .Glowmap = shad.HasGlowmap,
                .Tree = shad.HasTreeAnim,
                .SubsurfaceLighting = If(IsSkShader(shad), shad.HasSoftlight, shad.SubsurfaceRolloff <> 0.0F),
                .RimLighting = If(IsSkShader(shad), shad.HasRimlight, shad.RimlightPower < Single.MaxValue),
                .RimPower = shad.RimlightPower,
                .GrayscaleToPaletteColor = shad.HasGreyscaleToPaletteColor,
                .GrayscaleToPaletteScale = shad.GrayscaleToPaletteScale,
                .FresnelPower = shad.FresnelPower,
                .HairTintColor = If(shad.IsTypeSkinTint,
                                    NifColor3ToMaterialRgb(shad.SkinTintColor),
                                    If(shad.IsTypeHairTint,
                                        NifColor3ToMaterialRgb(shad.HairTintColor),
                                        CUInt(&H808080UI))),
                .Smoothness = If(IsSkShader(shad),
                                  SseGlossinessToSmoothness(shad.Glossiness),
                                  shad.Smoothness),
                .SubsurfaceLightingRolloff = If(IsSkShader(shad), shad.Softlight, shad.SubsurfaceRolloff),
                .ExternalEmittance = shad.HasExternalEmittance,
                .EnvironmentMappingEye = shad.HasEyeEnvironmentMapping,
                .RootMaterialPath = If(shad.RootMaterialName, ""),
                .ScreenSpaceReflections = shad.UseScreenSpaceReflections,
                .WetnessControlScreenSpaceReflections = shad.WetnessControl_UseSSR,
                .RefractionPower = shad.RefractionStrength,
                .WetnessControlSpecScale = shad.Wetness.SpecScale,
                .WetnessControlSpecPowerScale = shad.Wetness.SpecPower,
                .WetnessControlSpecMinvar = shad.Wetness.MinVar,
                .WetnessControlEnvMapScale = shad.Wetness.EnvMapScale,
                .WetnessControlFresnelPower = shad.Wetness.FresnelPower,
                .WetnessControlMetalness = shad.Wetness.Metalness,
                .CastShadows = ShaderHelper.HasFlagSF1(shad, CastShadowsFlagValue(shad)),
                .HideSecret = ShaderHelper.HasFlagSF1(shad, HideSecretFlagValue(shad)),
                .Decal = ShaderHelper.HasFlagSF1(shad, DecalFlagValue(shad)),
                .DecalNoFade = ShaderHelper.HasFlagSF2(shad, NoFadeFlagValue(shad)),
                .ZBufferWrite = ShaderHelper.HasFlagSF2(shad, ZBufferWriteFlagValue(shad)),
                .ZBufferTest = ShaderHelper.HasFlagSF1(shad, ZBufferTestFlagValue(shad)),
                .Refraction = ShaderHelper.HasFlagSF1(shad, RefractionFlagValue(shad)),
                .AnisoLighting = ShaderHelper.HasFlagSF2(shad, AnisotropicLightingFlagValue(shad)),
                .Tessellate = (Not IsSkShader(shad)) AndAlso ((shad.ShaderFlags_F4SPF1 And NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Tessellate) <> 0),
                .SkewSpecularAlpha = (Not IsSkShader(shad)) AndAlso ((shad.ShaderFlags_F4SPF2 And NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Skew_Specular_Alpha) <> 0)
            }
            If Not IsNothing(shad.TextureSetRef) AndAlso shad.TextureSetRef.Index <> -1 Then
                Dim texset = TryCast(Nif.Blocks(shad.TextureSetRef.Index), BSShaderTextureSet)
                ReadBgsmTexturesFromTextureSet(mat, texset, IsSkShader(shad), _EnvmapMaskPath)
            End If
            _slot2OfSkyrim = IsSkShader(shad)                                                       ' also without a texture set: the writer makes it one
        Else
            mat = New BGSM
        End If
        mat.Version = DefaultMaterialVersionForNif(Nif)
        mat.AlphaTest = False
        mat.AlphaTestRef = 128
        mat.AlphaBlendMode = AlphaBlendModeType.None
        Underlying_Material = mat
        ' Guard: a null shader (NIF without a BSLightingShaderProperty) must not NRE here.
        ' ShaderType_SK_FO4 is the unified accessor — same backing field as ShaderType in NiObjectNET,
        ' used consistently with Save_To_Shader.
        ' Without a shader the values are EstadoLimpio's (the new instance's), set above.
        If Not IsNothing(shad) Then
            _NifShaderType = shad.ShaderType_SK_FO4
            _NifEyeEnvironmentMapping = ShaderHelper.HasFlagSF1(shad, EyeEnvironmentMappingFlagValue(shad))
            _skinTintAlpha = shad.SkinTintAlpha
            _NifGlossiness = shad.Glossiness
            _NifGlossinessFromShader = True
        End If
        ApplyAlphaPropertyFromNif(shap, Nif)
        ' NO llamar ApplyShaderTypeToBgsm acá: los flags ya vienen FIELES del shader (Facegen/
        ' SkinTint/Hair/Tree/Glowmap/EnvMapping leídos arriba, incluido .Hair desde el flag F4 y
        ' .Tree desde HasTreeAnim). La llamada con semántica de asignación PISABA esos flags
        ' cuando el tipo no era el correspondiente (humanhair01 perdía bHair; 118.996 tree shapes
        ' perdían bTree) — medido con el probe `typeflags`.
        ClearDirty()
    End Sub

    Private Sub ApplyAlphaPropertyFromNif(shap As INiShape, Nif As Nifcontent_Class_Manolo)
        ' The game of the NIF, also for a shape without a material file (NIF-inline shader): FaceGenAlphaWriterApplies needs it.
        _nifIsFo4 = Nif IsNot Nothing AndAlso Nif.Header IsNot Nothing AndAlso Nif.Header.Version.IsFO4
        Dim alp As NiAlphaProperty = Nothing
        If shap IsNot Nothing AndAlso Not IsNothing(shap.AlphaPropertyRef) AndAlso shap.AlphaPropertyRef.Index <> -1 Then
            alp = TryCast(Nif.Blocks(shap.AlphaPropertyRef.Index), NiAlphaProperty)
        End If
        CopiarAlphaDelNif(alp)
        If alp Is Nothing Then
            Underlying_Material.AlphaTest = False
            Underlying_Material.AlphaTestRef = 128
            _suppressAutoPromotion = True
            Try
                _alphaBlendEnabled = False
                _blendFunctionSource = NiflySharp.Enums.AlphaFunction.SRC_ALPHA
                _blendFunctionDest = NiflySharp.Enums.AlphaFunction.INV_SRC_ALPHA
            Finally
                _suppressAutoPromotion = False
            End Try
            Underlying_Material.AlphaBlendMode = AlphaBlendModeType.None
            Return
        End If
        Underlying_Material.AlphaTest = alp.Flags.AlphaTest
        Underlying_Material.AlphaTestRef = alp.Threshold
        _suppressAutoPromotion = True
        Try
            _alphaBlendEnabled = alp.Flags.AlphaBlend
            _blendFunctionSource = alp.Flags.SourceBlendMode
            _blendFunctionDest = alp.Flags.DestinationBlendMode
        Finally
            _suppressAutoPromotion = False
        End Try
        Underlying_Material.AlphaBlendMode = ClassifyTuple(_alphaBlendEnabled, _blendFunctionSource, _blendFunctionDest)
    End Sub

    Public Sub Create_From_Shader(Nif As Nifcontent_Class_Manolo, shap As INiShape, shad As BSEffectShaderProperty)
        If Nif.Valid = False Then Exit Sub
        EnsureShaderGameType(shad, Nif)
        EstadoLimpio()
        Dim mat As BGEM
        If Not IsNothing(shad) Then
            mat = New BGEM With {
            .TwoSided = shad.DoubleSided,
            .BaseTexture = If(shad.SourceTexture?.Content, String.Empty),
            .GrayscaleTexture = If(shad.GreyscaleTexture?.Content, String.Empty),
            .NormalTexture = If(shad.NormalTexture?.Content, String.Empty),
            .EnvmapMaskTexture = If(shad.EnvMaskTexture?.Content, String.Empty),
            .EnvmapTexture = If(shad.EnvMapTexture?.Content, String.Empty),
            .LightingTexture = If(shad.LightingTexture?.Content, String.Empty),
            .SpecularTexture = If(shad.ReflectanceTexture?.Content, String.Empty),
            .GlowTexture = If(shad.EmitGradientTexture?.Content, String.Empty),
            .UOffset = shad.UVOffset.U,
            .VOffset = shad.UVOffset.V,
            .UScale = shad.UVScale.U,
            .VScale = shad.UVScale.V,
            .EnvironmentMapping = shad.HasEnvironmentMapping,
            .EnvironmentMappingMaskScale = shad.EnvironmentMapScale,
            .EmittanceColor = NifColor3ToMaterialRgb(shad.EmittanceColor),
            .FalloffEnabled = ShaderHelper.HasFlagSF1(shad, ShaderHelper.FalloffFlagValue(shad)),
            .FalloffColorEnabled = Not IsSkShader(shad) AndAlso (shad.ShaderFlags_F4SPF1 And NiflySharp.Enums.Fallout4ShaderPropertyFlags1.RGB_Falloff) <> 0,
            .GrayscaleToPaletteColor = shad.HasGreyscaleToPaletteColor,
            .GrayscaleToPaletteAlpha = shad.HasGreyscaleToPaletteAlpha,
            .EffectLightingEnabled = (If(IsSkShader(shad),
                                        (shad.ShaderFlags_SSPF2 And NiflySharp.Enums.SkyrimShaderPropertyFlags2.Effect_Lighting) <> 0,
                                        (shad.ShaderFlags_F4SPF2 And NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Effect_Lighting) <> 0)),
            .BaseColor = NifColor4ToMaterialRgb(shad.BaseColor),
            .BaseColorScale = shad.BaseColorScale,
            .FalloffStartAngle = shad.FalloffStartAngle,
            .FalloffStopAngle = shad.FalloffStopAngle,
            .FalloffStartOpacity = shad.FalloffStartOpacity,
            .FalloffStopOpacity = shad.FalloffStopOpacity,
            .LightingInfluence = shad.LightingInfluence / 255.0F,
            .SoftDepth = shad.SoftFalloffDepth,
            .Glowmap = shad.HasGlowmap,
            .EnvmapMinLOD = shad.EnvMapMinLOD,
            .BloodEnabled = ShaderHelper.HasFlagSF2(shad, WeaponBloodFlagValue(shad)),
            .SoftEnabled = ShaderHelper.HasFlagSF1(shad, SoftEffectFlagValue(shad)),
            .Decal = ShaderHelper.HasFlagSF1(shad, DecalFlagValue(shad)),
            .DecalNoFade = ShaderHelper.HasFlagSF2(shad, NoFadeFlagValue(shad)),
            .ZBufferWrite = ShaderHelper.HasFlagSF2(shad, ZBufferWriteFlagValue(shad)),
            .ZBufferTest = ShaderHelper.HasFlagSF1(shad, ZBufferTestFlagValue(shad)),
            .Refraction = ShaderHelper.HasFlagSF1(shad, RefractionFlagValue(shad))
                       }
        Else
            mat = New BGEM
        End If
        ' EL BIT Cast_Shadows NO PUEDE IR EN EL `With`: el BGEM no tiene ese campo. Va al respaldo del
        ' wrapper, que es de donde lo lee la propiedad cuando el material no es BGSM. Sin leerlo acá, toda
        ' shape con effect shader queda en False y ninguna proyecta sombra.
        _castShadowsDelNif = shad IsNot Nothing AndAlso ShaderHelper.HasFlagSF1(shad, CastShadowsFlagValue(shad))
        mat.Version = DefaultMaterialVersionForNif(Nif)
        mat.AlphaTest = False
        mat.AlphaTestRef = 128
        mat.AlphaBlendMode = AlphaBlendModeType.None
        If shad IsNot Nothing Then
            mat.Alpha = shad.BaseColor.A
        End If
        Underlying_Material = mat
        ApplyAlphaPropertyFromNif(shap, Nif)
        ClearDirty()
    End Sub
    ''' <param name="transcription">The bake / export transcription that cuts the material file link: the material's colours are
    ''' written as resolved (byte-identical to the closed bake) and the NiAlphaProperty carries the engine's alpha state
    ''' (WriteAlphaPropertyToShape). Outside a transcription the block keeps a colour nobody changed.</param>
    Public Sub Save_To_Shader(Nif As Nifcontent_Class_Manolo, shap As INiShape, shad As BSEffectShaderProperty, Optional transcription As Boolean = False)
        If Nif.Valid = False Then Exit Sub
        Dim Mat = DirectCast(Underlying_Material, BGEM)
        ' SIEMPRE se re-deriva del header del NIF **DESTINO**, no sólo cuando viene en None: el
        ' único que sabe qué vocabulario de flags corresponde es el archivo donde se está ESCRIBIENDO.
        ' Si el bloque arrastra un Type viejo — leído de otro NIF, o estampado por EnsureShaderGameType
        ' durante la LECTURA — ese valor NO puede ganarle al destino: los switch de ShaderHelper caen a
        ' `_ => false` y el material se escribiría con el idioma equivocado, EN SILENCIO. Cuando el Type
        ' ya es el correcto (todos los casos vivos hoy) re-derivarlo da el mismo valor: no-op.
        Dim streamVer = Nif.Header.Version.StreamVersion
        If streamVer = 155 Then
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.FO76SF
        ElseIf streamVer >= 130 Then
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.FO4
        Else
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.SK
        End If
        shad.DoubleSided = Mat.TwoSided
        shad.UVOffset = New TexCoord(Mat.UOffset, Mat.VOffset)
        shad.UVScale = New TexCoord(Mat.UScale, Mat.VScale)
        shad.HasEnvironmentMapping = Mat.EnvironmentMapping
        shad.EnvironmentMapScale = Mat.EnvironmentMappingMaskScale
        shad.EmittanceColor = NifColor3ForSave(shad.EmittanceColor, Mat.EmittanceColor, keepBlock:=Not transcription)
        EnsureNiString4(shad.SourceTexture, Mat.BaseTexture)
        EnsureNiString4(shad.NormalTexture, Mat.NormalTexture)
        EnsureNiString4(shad.GreyscaleTexture, Mat.GrayscaleTexture)
        EnsureNiString4(shad.EnvMapTexture, Mat.EnvmapTexture)
        EnsureNiString4(shad.EnvMaskTexture, Mat.EnvmapMaskTexture)
        EnsureNiString4(shad.LightingTexture, Mat.LightingTexture)
        EnsureNiString4(shad.ReflectanceTexture, Mat.SpecularTexture)
        EnsureNiString4(shad.EmitGradientTexture, Mat.GlowTexture)

        shad.BaseColor = NifColor4ForSave(shad.BaseColor, Mat.BaseColor, Mat.Alpha, keepBlock:=Not transcription)
        shad.BaseColorScale = Mat.BaseColorScale
        shad.FalloffStartAngle = Mat.FalloffStartAngle
        shad.FalloffStopAngle = Mat.FalloffStopAngle
        shad.FalloffStartOpacity = Mat.FalloffStartOpacity
        shad.FalloffStopOpacity = Mat.FalloffStopOpacity
        shad.LightingInfluence = CByte(Math.Min(255, Math.Max(0, CInt(Mat.LightingInfluence * 255.0F))))
        shad.HasGreyscaleToPaletteAlpha = Mat.GrayscaleToPaletteAlpha
        shad.HasGreyscaleToPaletteColor = Mat.GrayscaleToPaletteColor
        If Mat.SoftEnabled Then shad.SoftFalloffDepth = Mat.SoftDepth
        shad.HasGlowmap = Mat.Glowmap
        shad.EnvMapMinLOD = Mat.EnvmapMinLOD

        ShaderHelper.SetFlagSF2(shad, WeaponBloodFlagValue(shad), Mat.BloodEnabled)
        ShaderHelper.SetFlagSF1(shad, SoftEffectFlagValue(shad), Mat.SoftEnabled)
        ' EL BIT SE ESCRIBE SIEMPRE. Dejarlo "como venia" no borra nada, pero vuelve la propiedad de SOLO
        ' LECTURA en la practica para BGEM: editarla en el grid no llega al archivo. Escribirlo cierra el
        ' round-trip — lo que se lee es lo que se escribe.
        ShaderHelper.SetFlagSF1(shad, CastShadowsFlagValue(shad), Me.CastShadows)
        ShaderHelper.SetFlagSF1(shad, DecalFlagValue(shad), Mat.Decal)
        ShaderHelper.SetFlagSF2(shad, NoFadeFlagValue(shad), Mat.DecalNoFade)
        ShaderHelper.SetFlagSF2(shad, ZBufferWriteFlagValue(shad), Mat.ZBufferWrite)
        ShaderHelper.SetFlagSF1(shad, ZBufferTestFlagValue(shad), Mat.ZBufferTest)
        ShaderHelper.SetFlagSF1(shad, RefractionFlagValue(shad), Mat.Refraction)
        ShaderHelper.SetFlagSF1(shad, ShaderHelper.FalloffFlagValue(shad), Mat.FalloffEnabled)

        If IsSkShader(shad) Then
            If Mat.EffectLightingEnabled Then
                shad.ShaderFlags_SSPF2 = shad.ShaderFlags_SSPF2 Or NiflySharp.Enums.SkyrimShaderPropertyFlags2.Effect_Lighting
            Else
                shad.ShaderFlags_SSPF2 = shad.ShaderFlags_SSPF2 And Not NiflySharp.Enums.SkyrimShaderPropertyFlags2.Effect_Lighting
            End If
        Else
            If Mat.EffectLightingEnabled Then
                shad.ShaderFlags_F4SPF2 = shad.ShaderFlags_F4SPF2 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Effect_Lighting
            Else
                shad.ShaderFlags_F4SPF2 = shad.ShaderFlags_F4SPF2 And Not NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Effect_Lighting
            End If
            If Mat.FalloffColorEnabled Then
                shad.ShaderFlags_F4SPF1 = shad.ShaderFlags_F4SPF1 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags1.RGB_Falloff
            Else
                shad.ShaderFlags_F4SPF1 = shad.ShaderFlags_F4SPF1 And Not NiflySharp.Enums.Fallout4ShaderPropertyFlags1.RGB_Falloff
            End If
        End If

        WriteAlphaPropertyToShape(shap, Nif, transcription)
    End Sub

    <Browsable(False)>
    Public ReadOnly Property ResolvedWetnessControlSpecScale As Single
        Get
            Return ResolvedWetness()(0)
        End Get
    End Property
    <Browsable(False)>
    Public ReadOnly Property ResolvedWetnessControlSpecPowerScale As Single
        Get
            Return ResolvedWetness()(1)
        End Get
    End Property
    <Browsable(False)>
    Public ReadOnly Property ResolvedWetnessControlSpecMinvar As Single
        Get
            Return ResolvedWetness()(2)
        End Get
    End Property
    <Browsable(False)>
    Public ReadOnly Property ResolvedWetnessControlEnvMapScale As Single
        Get
            Return ResolvedWetness()(3)
        End Get
    End Property
    <Browsable(False)>
    Public ReadOnly Property ResolvedWetnessControlFresnelPower As Single
        Get
            Return ResolvedWetness()(4)
        End Get
    End Property
    <Browsable(False)>
    Public ReadOnly Property ResolvedWetnessControlMetalness As Single
        Get
            Return ResolvedWetness()(5)
        End Get
    End Property
    Private _resolvedWetnessCache As Single()
    Private _resolvedWetnessRaw As Single()
    ' Entradas NO-crudas de la resolución (eligen el template del fallback / la cadena). El cache
    ' debe invalidarse si cambian, no solo la wetness cruda — si no, queda stale: el valor cacheado
    ' en el primer render refleja el estado de ESE momento aunque luego cambien flags/root.
    Private _resolvedWetnessRootPath As String = Nothing
    Private _resolvedWetnessFacegen As Boolean
    Private _resolvedWetnessSkinTint As Boolean
    Private _resolvedWetnessValid As Boolean = False

    Private Function ResolvedWetness() As Single()
        Dim bgsm = TryCast(Underlying_Material, BGSM)
        ' No BGSM yet → -1 across the board, uncached: a wrapper can be constructed with the default
        ' BGEM and have its BGSM assigned later, and that first real read must still resolve.
        If bgsm Is Nothing Then Return New Single() {-1.0F, -1.0F, -1.0F, -1.0F, -1.0F, -1.0F}
        Dim raw() As Single = {bgsm.WetnessControlSpecScale, bgsm.WetnessControlSpecPowerScale,
                               bgsm.WetnessControlSpecMinvar, bgsm.WetnessControlEnvMapScale,
                               bgsm.WetnessControlFresnelPower, bgsm.WetnessControlMetalness}
        ' Cache válido solo si TODAS las entradas de ResolveEffectiveWetness coinciden con las
        ' cacheadas: wetness cruda + RootMaterialPath + Facegen + SkinTint. MEDIDO: keyear sólo por la
        ' cruda deja el Resolved* stale y produce un falso "material modificado" en WM Revisa_Material
        ' (live cacheado 0.8 vs recomputado 0.6 con entradas idénticas).
        If Not _resolvedWetnessValid _
           OrElse Not SameRawWetness(raw, _resolvedWetnessRaw) _
           OrElse Not String.Equals(If(bgsm.RootMaterialPath, ""), If(_resolvedWetnessRootPath, ""), StringComparison.OrdinalIgnoreCase) _
           OrElse bgsm.Facegen <> _resolvedWetnessFacegen _
           OrElse bgsm.SkinTint <> _resolvedWetnessSkinTint Then
            _resolvedWetnessCache = ResolveEffectiveWetness(bgsm)
            _resolvedWetnessRaw = raw
            _resolvedWetnessRootPath = bgsm.RootMaterialPath
            _resolvedWetnessFacegen = bgsm.Facegen
            _resolvedWetnessSkinTint = bgsm.SkinTint
            _resolvedWetnessValid = True
        End If
        Return _resolvedWetnessCache
    End Function
    ''' <summary>User decision rev-43 b: in the NPC Manager preview a FaceGen part (a head part) draws with the wetness the FaceGen
    ''' bake writes inline (ResolvedWetness*), the values the engine reads from the baked NIF. Set by NpcMaterialResolver; the bake
    ''' does not read it. Sub / Function on purpose: GetDifferences reflects public properties.</summary>
    Public Sub MarkWetnessAsBaked()
        _wetnessAsBaked = True
    End Sub
    Private _wetnessAsBaked As Boolean

    ''' <summary>The WetnessControl values the FO4 G-buffer constants read (mat+0x94..0xA8): ResolvedWetness* for a part marked by
    ''' MarkWetnessAsBaked, the material's own otherwise.</summary>
    Public Function EngineWetness() As (SpecScale As Single, SpecPowerScale As Single, SpecMinvar As Single, EnvMapScale As Single, FresnelPower As Single, Metalness As Single)
        If _wetnessAsBaked Then
            Dim r = ResolvedWetness()
            Return (r(0), r(1), r(2), r(3), r(4), r(5))
        End If
        Return (WetnessControlSpecScale, WetnessControlSpecPowerScale, WetnessControlSpecMinvar, WetnessControlEnvMapScale,
                WetnessControlFresnelPower, WetnessControlMetalness)
    End Function

    Private Shared Function SameRawWetness(a As Single(), b As Single()) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return False
        For i = 0 To 5
            If a(i) <> b(i) Then Return False
        Next
        Return True
    End Function

    Private Const DefaultWetTemplate As String = "template/defaultTemplate_wet.bgsm"
    Private Const SkinWetTemplate As String = "template/SkinTemplate_Wet.bgsm"

    Private Function ResolveEffectiveWetness(bgsm As BGSM) As Single()
        Const SENTINEL As Single = -1.0F
        Dim eff() As Single = {bgsm.WetnessControlSpecScale, bgsm.WetnessControlSpecPowerScale, bgsm.WetnessControlSpecMinvar,
                               bgsm.WetnessControlEnvMapScale, bgsm.WetnessControlFresnelPower, bgsm.WetnessControlMetalness}
        Dim rootPath = bgsm.RootMaterialPath
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim defaultApplied = False
        Dim depth = 0
        While depth < 16 AndAlso Array.IndexOf(eff, SENTINEL) >= 0
            If String.IsNullOrEmpty(rootPath) Then
                ' Explicit chain ended but fields remain -1 → inherit from the engine template, once.
                ' CK resuelve materiales de PIEL/CARA (Facegen/SkinTint) desde SkinTemplate_Wet (0.6...),
                ' los genéricos desde defaultTemplate_wet (0.8...). Las shapes de cabeza ghoul embeben el
                ' shader con RootMaterialName='' (matPath='') → caen acá; CK las bakea 0.6 (SkinTemplate),
                ' no 0.8. Las cabezas humanas referencian su .bgsm externo (root=SkinTemplate explícito) y
                ' nunca llegan a este fallback. Verificado con GhoulMatProbe + el log SHAPEMAT-FINAL
                ' (root=''). SkinTemplate_Wet a su vez encadena a defaultTemplate_wet para lo que no cubra.
                If defaultApplied Then Exit While
                rootPath = If(bgsm.Facegen OrElse bgsm.SkinTint, SkinWetTemplate, DefaultWetTemplate)
                defaultApplied = True
            End If
            Dim key = MaterialKeyOf(rootPath)
            If Not seen.Add(key.ToLowerInvariant()) Then Exit While   ' cycle guard (incl. default self-ref)
            Dim parent = LoadBgsmByKey(key)
            If parent Is Nothing Then Exit While
            Dim pv() As Single = {parent.WetnessControlSpecScale, parent.WetnessControlSpecPowerScale, parent.WetnessControlSpecMinvar,
                                  parent.WetnessControlEnvMapScale, parent.WetnessControlFresnelPower, parent.WetnessControlMetalness}
            For i = 0 To 5
                If eff(i) = SENTINEL AndAlso pv(i) <> SENTINEL Then eff(i) = pv(i)
            Next
            rootPath = parent.RootMaterialPath
            depth += 1
        End While
        Return eff
    End Function
    ''' <summary>The archive key of a material path a material file or a NIF names (the engine prepends "materials" to the name,
    ''' 0x1417A9B86..0x1417A9B92).</summary>
    Private Shared Function MaterialKeyOf(path As String) As String
        Return MaterialsPrefix & CorrectMaterialPath(path).StripPrefix(MaterialsPrefix)
    End Function

    Private _engineRootName As String = Nothing
    Private _engineRootBytes As Byte()
    Private _engineRootWetness As Single()

    ''' <summary>The root material's six raw WetnessControl values (SpecScale, SpecPowerScale, SpecMinvar, EnvMapScale, FresnelPower,
    ''' Metalness: [res+0x20]+0x3C..0x50, 0x1421CE216..0x1421CE31C) as the engine loads it for the -1 completion (one level, no chain);
    ''' Nothing when it does not load (the -1 stay). Cached by name AND by the archive bytes' identity (FilesDictionary drops its bytes
    ''' cache entry when the file changes, so a root edited in the session is read again).</summary>
    Friend Function EngineRootWetness(rootName As String) As Single()
        Dim bytes = FilesDictionary_class.GetBytes(MaterialKeyOf(rootName))
        If _engineRootName IsNot Nothing AndAlso String.Equals(rootName, _engineRootName, StringComparison.OrdinalIgnoreCase) AndAlso
           ReferenceEquals(bytes, _engineRootBytes) Then Return _engineRootWetness
        Dim root = BgsmFromBytes(bytes)
        _engineRootName = rootName
        _engineRootBytes = bytes
        _engineRootWetness = If(root Is Nothing, Nothing,
                                {root.WetnessControlSpecScale, root.WetnessControlSpecPowerScale, root.WetnessControlSpecMinvar,
                                 root.WetnessControlEnvMapScale, root.WetnessControlFresnelPower, root.WetnessControlMetalness})
        Return _engineRootWetness
    End Function

    ''' <summary>rev-43 b: this part draws with the wetness the FaceGen bake writes (MarkWetnessAsBaked; EngineWetness returns it).</summary>
    Friend Function WetnessIsBaked() As Boolean
        Return _wetnessAsBaked
    End Function

    Private Shared Function LoadBgsmByKey(key As String) As BGSM
        Return BgsmFromBytes(FilesDictionary_class.GetBytes(key))
    End Function

    ''' <summary>A material file's bytes as the engine reads them (binary or JSON, a raw blend pair tolerated: MaterialFileReader);
    ''' Nothing when empty or unreadable.</summary>
    Private Shared Function BgsmFromBytes(bytes As Byte()) As BGSM
        Try
            If bytes Is Nothing OrElse bytes.Length = 0 Then Return Nothing
            ' As the engine reads it (binary or JSON, a raw blend pair tolerated): MaterialFileReader.
            Return DirectCast(MaterialFileReader.Leer(bytes, GetType(BGSM)).Material, BGSM)
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Vuelca el skin-tone de ESTE material (color + alpha) al shader INLINE de un shape.
    ''' Único escritor del campo: lo llaman el bake vía <see cref="Save_To_Shader"/> y el export a NIF,
    ''' que necesita el MISMO gesto sin reescribir el resto del shader. No-op si el material no es de piel.
    ''' <para>EL GATE DEL TIPO ES DEL CALLER, no de acá. `Skin Tint Color` sólo se SERIALIZA con
    ''' `Shader Type == 5 (SkinTint)` y `Skin Tint Alpha` sólo en FO4 (nif.xml, BSLightingShaderProperty):
    ''' escribirlo con otro tipo no rompe nada pero no viaja. Este método no fuerza el tipo — cambiarlo
    ''' cambiaría el sombreado, que es otra cosa que copiar un color.</para>
    ''' <para>MISMO problema que la Glossiness (ver NifGlossinessStillMatchesSmoothness). El viaje
    ''' Color3(float) → bytes (NifColor3ToMaterialRgb) → Color3 (MaterialRgbToNifColor3) es LOSSY:
    ''' cuantiza a la grilla de 1/255 por canal (0,37 → 0,36862746). NO acumula — MEDIDO: el segundo
    ''' guardado ya no mueve el valor. Es pérdida de UNA sola vez.
    ''' Guard: si el Color3 que YA tiene el shader proyecta exactamente a los bytes del material,
    ''' nadie lo tocó ⇒ no se reescribe y el valor original sobrevive bit a bit. Sólo se toma el atajo con
    ''' TintColorScale neutro: con escala ≠ 1 lectura y escritura no son inversas y la comparación no valdría.</para>
    ''' <para>El guard NO puede suprimir un valor derivado: `SkinTintColor` y `HairTintColor` del material
    ''' son EL MISMO campo del BGSM (ver el getter de SkinTintColor), así que cuando el resolver escribe el
    ''' tono de piel del actor (ver <c>NpcMaterialResolver</c>) el valor DIFIERE del que trae el shader y el guard
    ''' no salta. Sólo saltea cuando escribir sería un no-op salvo por la cuantización. El guard es el del escritor
    ''' único de colores del guardado (NifColor3ForSave). El HairTintColor de Save_To_Shader en una TRANSCRIPCIÓN (bake /
    ''' export) se escribe SIEMPRE, sin guard: ahí es un valor DERIVADO del CLFM del NPC (2 × CLFM, paridad con el CK —
    ''' verificado byte-exacto: NPC 0x00016F04 → CLFM HairColor12BlackTrue (16,18,18) → NIF horneado (32,36,36)/255) y el
    ''' material no se leyó de ese bloque. Fuera de una transcripción lleva el guard.</para></summary>
    Public Sub WriteSkinTintToShader(shad As BSLightingShaderProperty)
        If shad Is Nothing Then Return
        Dim mat = TryCast(Underlying_Material, BGSM)
        If mat Is Nothing OrElse Not mat.SkinTint Then Return
        shad.SkinTintColor = NifColor3ForSave(shad.SkinTintColor, mat.HairTintColor, Me.TintColorScale)
        shad.SkinTintAlpha = Me.SkinTintAlpha
    End Sub

    ''' <param name="transcription">The bake / export transcription that cuts the material file link: wetness written completed,
    ''' the material's colours written as resolved (byte-identical to the closed bake) and the NiAlphaProperty carrying the
    ''' engine's alpha state (WriteAlphaPropertyToShape). Outside a transcription the block keeps a colour nobody changed and its
    ''' own wetness.</param>
    ''' <summary>SIEMPRE se re-deriva del header del NIF **DESTINO**, no sólo cuando viene en None: el
    ''' único que sabe qué vocabulario de flags corresponde es el archivo donde se está ESCRIBIENDO.
    ''' Si el bloque arrastra un Type viejo — leído de otro NIF, o estampado por EnsureShaderGameType
    ''' durante la LECTURA — ese valor NO puede ganarle al destino: los switch de ShaderHelper caen a
    ''' `_ => false` y el material se escribiría con el idioma equivocado, EN SILENCIO. Cuando el Type
    ''' ya es el correcto (todos los casos vivos hoy) re-derivarlo da el mismo valor: no-op.</summary>
    Private Shared Sub FijarJuegoDelDestino(shad As BSLightingShaderProperty, Nif As Nifcontent_Class_Manolo)
        Dim streamVer = Nif.Header.Version.StreamVersion
        If streamVer = 155 Then
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.FO76SF
        ElseIf streamVer >= 130 Then
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.FO4
        Else
            shad.Type = NiflySharp.Helpers.ShaderHelper.ShaderGameType.SK
        End If
    End Sub

    ''' <summary>⛔ ESCRITOR UNICO del Shader Type y de los bits que lo deciden: tipo = <see cref="TipoDelBloque"/>; bits 7 / 38 / 10 / 21 /
    ''' 18 = los bools del material (con archivo FO4 son los bytes que el aplicador copia, 0x14216AF90); bit 17 = <see cref="OjoDelBloque"/>;
    ''' bit 56 con archivo FO4 = el byte +0x14A del archivo (<see cref="Fo4GBufferTechnique.MultiLayerByteOfAFile"/>). Con archivo FO4 el
    ''' bloque queda como lo guarda el CK: los flags mergeados (BSShaderProperty::SaveBinary CK 0x142BC3171..3181) y la clase que el factory
    ''' saca de ellos (SaveBinary CK 0x142BD96C0), o sea tipo == cascada(flags del bloque). Skyrim: el tipo del bloque y las convenciones
    ''' tipo-&gt;flag de SSE (assert-on); si el tipo CAMBIA fuera de una transcripcion, tambien se apagan las marcas de los otros tipos
    ''' (<see cref="DejarSoloLaMarcaDelTipo"/>). Lo usan Save_To_Shader, el guardado FO4 de Wardrobe Manager (SetRelatedMaterial) y el selector de
    ''' tipo del editor. Skin_Tint y Face cierran la asimetria lector/escritor: Create_From_Shader los LEE del flag F4SPF1, y sin
    ''' escritor el bit rancio mandaba en cuanto se cortaba el nombre del .bgsm (bake y export).</summary>
    ''' <param name="flagsConEseTipo">Los flags (<see cref="FlagsDelBloqueSse"/>) que el bloque tenia la ultima vez que fue del tipo que se escribe: volver a un
    ''' tipo le devuelve su marca como estaba. Nothing = el bloque nunca fue de ese tipo.</param>
    Public Sub EscribirTipoEnBloque(Nif As Nifcontent_Class_Manolo, shad As BSLightingShaderProperty, Optional transcription As Boolean = False, Optional flagsConEseTipo As ULong? = Nothing)
        Dim Mat = DirectCast(Underlying_Material, BGSM)
        FijarJuegoDelDestino(shad, Nif)
        Dim sk = IsSkShader(shad)
        Dim tipo = TipoDelBloque(transcription, sk)
        ' E2 (23-dic): lo que el bloque de Skyrim trae ANTES de escribirlo. Un guardado que no cambia el tipo no le agrega la marca del tipo a un
        ' bloque que no la tenia: el motor lee la marca, no el tipo, y la pieza se dibujaba distinta (un decal HairTint, 0x14151B38D..3C0).
        Dim cambia = shad.ShaderType_SK_FO4 <> tipo
        Dim marcasNuevas = transcription OrElse cambia
#If DEBUG Then
        ' WmMismaEscenaGate --mode editor-errors [e2 save] [e2 save skin]: the type's flags asserted by every save.
        If Fo4GBufferConstants.GateMutantOn("ed10-marks-always") Then marcasNuevas = True
#End If
        Dim traia1 = shad.ShaderFlags_SSPF1, traia2 = shad.ShaderFlags_SSPF2
        shad.ShaderType_SK_FO4 = tipo
        shad.HasEnvironmentMapping = Mat.EnvironmentMapping
        ' Convenciones tipo→flag de Skyrim (sweep SSE: ~99-100% en 73.128 shapes
        ' vanilla): sin su flag el engine SK no aplica el comportamiento del tipo (un SkinTint
        ' sin FaceGen_RGB_Tint no tintea). Aca solo se prende; las de los otros tipos las apaga, si el
        ' tipo cambio, DejarSoloLaMarcaDelTipo (abajo). Miembros verificados en
        ' Bitflags.SkyrimShaderPropertyFlags{1,2}.g.cs. Path FO4 intocado.
        ' E2: con el tipo cambiado (o en una transcripcion) se prende la marca; sin cambio, solo la que el bloque ya traia.
        If sk Then
            Dim marca1 As NiflySharp.Enums.SkyrimShaderPropertyFlags1 = 0, marca2 As NiflySharp.Enums.SkyrimShaderPropertyFlags2 = 0
            Select Case tipo
                Case NiflySharp.Enums.BSLightingShaderType.FaceTint
                    marca1 = NiflySharp.Enums.SkyrimShaderPropertyFlags1.Facegen_Detail_Map
                    marca2 = NiflySharp.Enums.SkyrimShaderPropertyFlags2.Soft_Lighting
                Case NiflySharp.Enums.BSLightingShaderType.SkinTint
                    marca1 = NiflySharp.Enums.SkyrimShaderPropertyFlags1.FaceGen_RGB_Tint
                Case NiflySharp.Enums.BSLightingShaderType.HairTint
                    marca1 = NiflySharp.Enums.SkyrimShaderPropertyFlags1.Hair_Soft_Lighting
                Case NiflySharp.Enums.BSLightingShaderType.GlowShader
                    marca2 = NiflySharp.Enums.SkyrimShaderPropertyFlags2.Glow_Map
                Case NiflySharp.Enums.BSLightingShaderType.EnvironmentMap
                    marca1 = NiflySharp.Enums.SkyrimShaderPropertyFlags1.Environment_Mapping
                Case NiflySharp.Enums.BSLightingShaderType.EyeEnvmap
                    marca1 = NiflySharp.Enums.SkyrimShaderPropertyFlags1.Eye_Environment_Mapping
            End Select
            shad.ShaderFlags_SSPF1 = shad.ShaderFlags_SSPF1 Or If(marcasNuevas, marca1, traia1 And marca1)
            shad.ShaderFlags_SSPF2 = shad.ShaderFlags_SSPF2 Or If(marcasNuevas, marca2, traia2 And marca2)
        End If
        ' DESPUES de las convenciones de SSE, en el orden de siempre: en Skyrim Glow_Map y Eye_Environment_Mapping quedan los del
        ' material aunque el tipo los afirme (asi escribia Save_To_Shader: el bloque tipo->flag antes, estos bits despues).
        shad.HasGlowmap = Mat.Glowmap
        ShaderHelper.SetFlagSF1(shad, HairFlagValue(shad), Mat.Hair)
        ShaderHelper.SetFlagSF1(shad, SkinTintFlagValue(shad), Mat.SkinTint)
        ShaderHelper.SetFlagSF1(shad, FacegenFlagValue(shad), Mat.Facegen)
        ShaderHelper.SetFlagSF1(shad, EyeEnvironmentMappingFlagValue(shad), OjoDelBloque(transcription, sk))
        If sk AndAlso cambia AndAlso Not transcription Then DejarSoloLaMarcaDelTipo(shad, tipo, flagsConEseTipo)
        If Not sk AndAlso ArchivoFo4Aplicado() Then
            shad.ShaderFlags_F4SPF2 = If(Fo4GBufferTechnique.MultiLayerByteOfAFile,
                                         shad.ShaderFlags_F4SPF2 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Multi_Layer_Parallax,
                                         shad.ShaderFlags_F4SPF2 And Not NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Multi_Layer_Parallax)
        End If
#If DEBUG Then
        ' Directed mutants of the gate fo4-shader-type (Fo4GBufferConstants.GateMutantOn, the one switch): one written bit / the type wrong.
        If Fo4GBufferConstants.GateMutantOn("st-write-type-default") Then shad.ShaderType_SK_FO4 = NiflySharp.Enums.BSLightingShaderType.Default
        If Fo4GBufferConstants.GateMutantOn("st-write-env") Then shad.HasEnvironmentMapping = Not Mat.EnvironmentMapping
        If Fo4GBufferConstants.GateMutantOn("st-write-glow") Then shad.HasGlowmap = Not Mat.Glowmap
        If Fo4GBufferConstants.GateMutantOn("st-write-hair") Then ShaderHelper.SetFlagSF1(shad, HairFlagValue(shad), Not Mat.Hair)
        If Fo4GBufferConstants.GateMutantOn("st-write-skin") Then ShaderHelper.SetFlagSF1(shad, SkinTintFlagValue(shad), Not Mat.SkinTint)
        If Fo4GBufferConstants.GateMutantOn("st-write-face") Then ShaderHelper.SetFlagSF1(shad, FacegenFlagValue(shad), Not Mat.Facegen)
        If Fo4GBufferConstants.GateMutantOn("st-write-eye-bgsm") Then ShaderHelper.SetFlagSF1(shad, EyeEnvironmentMappingFlagValue(shad), Mat.EnvironmentMappingEye)
        If Fo4GBufferConstants.GateMutantOn("st-write-ml56") AndAlso Not sk Then shad.ShaderFlags_F4SPF2 = shad.ShaderFlags_F4SPF2 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Multi_Layer_Parallax
        If Fo4GBufferConstants.GateMutantOn("st-sse-conventions") AndAlso sk Then
            shad.ShaderFlags_SSPF1 = shad.ShaderFlags_SSPF1 And Not (NiflySharp.Enums.SkyrimShaderPropertyFlags1.Facegen_Detail_Map Or NiflySharp.Enums.SkyrimShaderPropertyFlags1.FaceGen_RGB_Tint Or NiflySharp.Enums.SkyrimShaderPropertyFlags1.Hair_Soft_Lighting Or NiflySharp.Enums.SkyrimShaderPropertyFlags1.Environment_Mapping)
            shad.ShaderFlags_SSPF2 = shad.ShaderFlags_SSPF2 And Not NiflySharp.Enums.SkyrimShaderPropertyFlags2.Soft_Lighting
        End If
#End If
    End Sub

    ''' <summary>LA MARCA DE CADA SHADER TYPE DE SKYRIM: el flag con el que el selector de la tecnica (0x14151AB5E..ADB5, SseRenderPassLaw.LitTechniqueType) da la
    ''' tecnica de ese tipo (bit 0..31 = SLSF1, 32..63 = SLSF2).</summary>
    Private Shared ReadOnly MarcasDeTipoSse As (Tipo As NiflySharp.Enums.BSLightingShaderType, Bitn As Integer)() = {
        (NiflySharp.Enums.BSLightingShaderType.EnvironmentMap, 7), (NiflySharp.Enums.BSLightingShaderType.GlowShader, 38), (NiflySharp.Enums.BSLightingShaderType.Parallax, 11),
        (NiflySharp.Enums.BSLightingShaderType.FaceTint, 10), (NiflySharp.Enums.BSLightingShaderType.SkinTint, 21), (NiflySharp.Enums.BSLightingShaderType.HairTint, 18),
        (NiflySharp.Enums.BSLightingShaderType.MultiLayerParallax, 56), (NiflySharp.Enums.BSLightingShaderType.EyeEnvmap, 17)}

    ''' <summary>Soft_Lighting (SLSF2 bit 25): lo prende la convencion de FaceTint, y no es la marca de ningun tipo.</summary>
    Private Const BitSoftLightingSse As Integer = 57

    ''' <summary>Las marcas que el material tambien lleva como casilla (Create_From_Shader los lee, Save_To_Shader y la vista los toman de ella).</summary>
    Private Shared ReadOnly CasillasDeMarcasSse As (Bitn As Integer, Leer As Func(Of FO4UnifiedMaterial_Class, Boolean), Poner As Action(Of FO4UnifiedMaterial_Class, Boolean))() = {
        (7, Function(m) m.EnvironmentMapping, Sub(m, v) m.EnvironmentMapping = v), (17, Function(m) m.EyeEnvironmentMapping, Sub(m, v) m.EyeEnvironmentMapping = v),
        (38, Function(m) m.Glowmap, Sub(m, v) m.Glowmap = v)}

    ''' <summary>SLSF1 | SLSF2 &lt;&lt; 32 de un bloque de Skyrim.</summary>
    Public Shared Function FlagsDelBloqueSse(shad As BSLightingShaderProperty) As ULong
        Return CULng(CUInt(shad.ShaderFlags_SSPF1)) Or (CULng(CUInt(shad.ShaderFlags_SSPF2)) << 32)
    End Function

    ''' <summary>EL TIPO DE UN BLOQUE DE SKYRIM CAMBIO: ninguna marca de otro tipo queda prendida. El tipo elige la clase del material y la marca la tecnica, y la carga
    ''' no las ata (0x141518860): una cabeza en Default con la marca de FaceTint se dibuja con la tecnica de la cara sobre una clase que no la tiene, negra.
    ''' El juego, cuando le cambia la clase a una cabeza, apaga la marca vieja: 0x14021EFD7..F001 (la 10) y 0x1404336BD..723 (la 10 y la 18), con SetFlag
    ''' 0x1414E7EF0 y SetMaterial 0x1414E8000. De 52.500 formas Default instaladas, ninguna trae la marca de otro tipo.
    ''' <para>La marca del tipo NUEVO la pusieron las convenciones de EscribirTipoEnBloque, o vuelve a ser la que el bloque tenia con ese tipo
    ''' (<paramref name="conEseTipo"/>), y con ella el Soft_Lighting que prende la convencion de FaceTint; por lo demas Soft_Lighting no se toca (el juego
    ''' tampoco lo toca en ese cambio).</para>
    ''' <para>Las casillas siguen al bloque, tambien en el estado limpio: con el material leido del bloque el tipo no es una edicion del material y no pide
    ''' guardarlo. Con un archivo de material la casilla es del ARCHIVO: se baja y queda como edicion sin guardar, igual que en Fallout 4 con un .bgsm.</para></summary>
    Private Sub DejarSoloLaMarcaDelTipo(shad As BSLightingShaderProperty, tipo As NiflySharp.Enums.BSLightingShaderType, conEseTipo As ULong?)
#If DEBUG Then
        ' WmMismaEscenaGate --mode editor-errors [e3 marks ...] and ParityGate fo4-shader-type-save [skyrim-marcas-ajenas]: the block as it was written before 24-dec-2026.
        If Fo4GBufferConstants.GateMutantOn("e3-old-marks-kept") Then Return
#End If
        Dim f = FlagsDelBloqueSse(shad)
        For Each m In MarcasDeTipoSse
            Dim b = 1UL << m.Bitn
            If m.Tipo <> tipo Then
                f = f And Not b
            ElseIf conEseTipo.HasValue Then
                f = (f And Not b) Or (conEseTipo.Value And b)
            End If
        Next
        If conEseTipo.HasValue Then f = (f And Not (1UL << BitSoftLightingSse)) Or (conEseTipo.Value And (1UL << BitSoftLightingSse))
        shad.ShaderFlags_SSPF1 = CType(CUInt(f And &HFFFFFFFFUL), NiflySharp.Enums.SkyrimShaderPropertyFlags1)
        shad.ShaderFlags_SSPF2 = CType(CUInt(f >> 32), NiflySharp.Enums.SkyrimShaderPropertyFlags2)
        For Each c In CasillasDeMarcasSse
            Dim v = ((f >> c.Bitn) And 1UL) <> 0UL
            If c.Leer(Me) = v Then Continue For
            If Not _materialPayloadApplied Then
                c.Poner(Me, v)
                If _cleanSnapshot IsNot Nothing Then c.Poner(_cleanSnapshot, v)
            ElseIf Not v OrElse (_cleanSnapshot IsNot Nothing AndAlso c.Leer(_cleanSnapshot)) Then
                c.Poner(Me, v)   ' v: vuelve a ser la del archivo
            End If
        Next
    End Sub

    ''' <param name="wetnessAsDrawn">A transcription writes the wetness the view draws (<see cref="Fo4EngineMaterial.DrawnWetness"/>: the scene export, the file read
    ''' by the engine) instead of the CK's FaceGen completion (the bake). The exported block has neither material file nor root: the engine completes nothing.</param>
    Public Sub Save_To_Shader(Nif As Nifcontent_Class_Manolo, shap As INiShape, shad As BSLightingShaderProperty, Optional envmapMaskPath As String = "", Optional transcription As Boolean = False,
                              Optional wetnessAsDrawn As Boolean = False)
        If Nif.Valid = False Then Exit Sub
        Dim Mat = DirectCast(Underlying_Material, BGSM)
        ' El tipo y sus bits primero (FijarJuegoDelDestino adentro): las escalas de abajo dependen del tipo escrito.
        EscribirTipoEnBloque(Nif, shad, transcription)
        shad.DoubleSided = Mat.TwoSided
        shad.UVOffset = New TexCoord(Mat.UOffset, Mat.VOffset)
        shad.UVScale = New TexCoord(Mat.UScale, Mat.VScale)
        shad.Emissive = Mat.EmitEnabled
        shad.EmissiveColor = NifColor4ForSave(shad.EmissiveColor, Mat.EmittanceColor, 0.0F, keepBlock:=Not transcription)
        shad.EmissiveMultiple = Mat.EmittanceMult
        shad.Alpha = Mat.Alpha
        ' Sin downgrade EnvironmentMap→Default cuando falta la textura: lo refuta vanilla (50.303 shapes
        ' EnvironmentMap sin textura conservan el tipo — probe `invariantes`). La invariante confirmada
        ' que SÍ se conserva: EnvironmentMapScale = 1.0 cuando env mapping está OFF (882k shapes).
        Dim effectiveEnvMapping = Mat.EnvironmentMapping
        If shad.ShaderType_SK_FO4 = NiflySharp.Enums.BSLightingShaderType.EyeEnvmap Then
            ' Simétrico a Create (lee EyeCubemapScale para IsTypeEyeEnvironmentMap).
            shad.EyeCubemapScale = Mat.EnvironmentMappingMaskScale
        Else
            shad.EnvironmentMapScale = If(effectiveEnvMapping, Mat.EnvironmentMappingMaskScale, 1.0F)
        End If
        ' Ver SmoothnessUnchangedSinceLoad: reconvertir Smoothness→Glossiness cuando el usuario NO tocó
        ' la Smoothness corrompe el valor (30.0 → 29,999996) y ACUMULA a cada guardado. Si no la tocó, se
        ' reescribe el crudo del NIF.
        If IsSkShader(shad) Then
            shad.Glossiness = If(NifGlossinessStillMatchesSmoothness(), _NifGlossiness, SmoothnessToSseGlossiness(Mat.Smoothness))
        Else
            shad.Smoothness = Mat.Smoothness
        End If
        ' Rolloff del soft-lighting al campo correcto por juego (simetrico con la lectura en ExtractFromNif):
        ' SSE lo guarda en Lighting Effect 1 y FO4 en SubsurfaceRolloff. Escribir siempre a SubsurfaceRolloff
        ' dejaba el valor en un campo que el motor SSE ignora, rompiendo el round-trip.
        ' ⛔ LA COMPUERTA POR EL FLAG ES SOLO DE FO4. En Skyrim el valor vive en el NIF y el CK lo copia
        ' VERBATIM, sin mirar el flag Soft_Lighting: medido sobre el FaceGeom vanilla del BSA, fuente y CK traen
        ' el bit APAGADO y aun asi LightingEffect1 = 0,3; con la compuerta puesta nuestro bake escribia 0 y
        ' destruia el campo en 14.616 shapes / 3.141 NPCs (97,7 % del corpus SSE).
        ' Por que no puede haber regresion: con el flag apagado el motor no consume LightingEffect1, asi que el
        ' valor es INERTE; y con el flag encendido, gatear o no gatear deja pasar el mismo valor.
        ' FO4 no se toca: alli la compuerta replica una del motor, verificada por RE en los dos binarios.
        If IsSkShader(shad) Then
            shad.Softlight = Mat.SubsurfaceLightingRolloff
        Else
            shad.SubsurfaceRolloff = If(Mat.SubsurfaceLighting, Mat.SubsurfaceLightingRolloff, 0.0F)
        End If
        shad.ModelSpace = Mat.ModelSpaceNormals
        ' TintColorScale sube el ×2 del pelo SSE al dominio FLOAT (el storage BGSM es de bytes, techo 1.0).
        shad.HairTintColor = NifColor3ForSave(shad.HairTintColor, Mat.HairTintColor, Me.TintColorScale, keepBlock:=Not transcription)
        ' El skin-tone tiene UN solo escritor, compartido con el export a NIF: WriteSkinTintToShader.
        WriteSkinTintToShader(shad)
        shad.HasBacklight = Mat.BackLighting
        ' GATE SOLO EN SKYRIM. ⛔ En FO4 el CK **no** gatea el power por el flag (no es simetrico con el
        ' rolloff): MEDIDO en los DOS binarios — en la transferencia BGSM -> material hay
        ' EXACTAMENTE DOS compuertas booleanas y ninguna es el backlight (una gatea fSubsurfaceLightingRolloff y
        ' la otra bWetnessControl_ScreenSpaceReflections). fBackLightPower y fRimPower se copian con un mov
        ' pelado, sin consultar bBackLighting.
        ' Alcance vanilla: 171 de los 6616 BGSM del BA2 tienen bBackLighting=False con power > 0 y el motor les
        ' aplica la transmision igual; ninguno es Facegen, asi que el bake de la cara no cambia por esto.
        ' En SKYRIM el gate SI corresponde: alli HasBacklight es un flag REAL del NIF, mientras que en FO4 se
        ' sintetiza con power > 0 al leer.
        shad.BacklightPower = If(Config_App.Current.Game = Config_App.Game_Enum.Skyrim AndAlso Not Mat.BackLighting,
                                 0.0F, Mat.BackLightPower)
        shad.HasSpecular = Mat.SpecularEnabled AndAlso Mat.SpecularMult <> 0.0F
        shad.SpecularColor = NifColor3ForSave(shad.SpecularColor, Mat.SpecularColor, keepBlock:=Not transcription)
        shad.SpecularStrength = Mat.SpecularMult
        shad.HasTreeAnim = Mat.Tree
        shad.HasSoftlight = Mat.SubsurfaceLighting
        shad.HasRimlight = Mat.RimLighting
        Dim streamVerForRim = Nif.Header.Version.StreamVersion
        If streamVerForRim >= 130 AndAlso streamVerForRim <= 139 Then
            shad.RimlightPower = Single.MaxValue
        Else
            shad.RimlightPower = Mat.RimPower
        End If
        shad.HasGreyscaleToPaletteColor = Mat.GrayscaleToPaletteColor
        shad.GrayscaleToPaletteScale = Mat.GrayscaleToPaletteScale
        shad.FresnelPower = Mat.FresnelPower

        shad.HasExternalEmittance = Mat.ExternalEmittance
        shad.RootMaterialName = Mat.RootMaterialPath
        shad.UseScreenSpaceReflections = Mat.ScreenSpaceReflections
        shad.WetnessControl_UseSSR = Mat.WetnessControlScreenSpaceReflections
        shad.RefractionStrength = Mat.RefractionPower
        ' Wetness: the material's own values - an untouched -1 stays -1 and the engine completes it from the root material at load
        ' (0x1421CE1B0). A transcription cuts the .bgsm link: the bake writes them completed, as the CK's FaceGen carries them, and the
        ' scene export as the view draws them (wetnessAsDrawn). Census of the save on unedited vanilla NIFs: 55 468 FO4 shapes were rewritten.
        Dim wet = shad.Wetness
        If transcription AndAlso wetnessAsDrawn Then
            Dim w = Fo4EngineMaterial.DrawnWetness(Me)
            wet.SpecScale = w(0) : wet.SpecPower = w(1) : wet.MinVar = w(2) : wet.EnvMapScale = w(3) : wet.FresnelPower = w(4) : wet.Metalness = w(5)
        ElseIf transcription Then
            wet.SpecScale = Me.ResolvedWetnessControlSpecScale
            wet.SpecPower = Me.ResolvedWetnessControlSpecPowerScale
            wet.MinVar = Me.ResolvedWetnessControlSpecMinvar
            wet.EnvMapScale = Me.ResolvedWetnessControlEnvMapScale
            wet.FresnelPower = Me.ResolvedWetnessControlFresnelPower
            wet.Metalness = Me.ResolvedWetnessControlMetalness
        Else
            wet.SpecScale = Mat.WetnessControlSpecScale
            wet.SpecPower = Mat.WetnessControlSpecPowerScale
            wet.MinVar = Mat.WetnessControlSpecMinvar
            wet.EnvMapScale = Mat.WetnessControlEnvMapScale
            wet.FresnelPower = Mat.WetnessControlFresnelPower
            wet.Metalness = Mat.WetnessControlMetalness
        End If
        shad.Wetness = wet

        ' P4: game-aware. For FO4 (the byte-faithful FaceGen path) these helpers return the same
        ' Fallout4ShaderPropertyFlags* values as before, so the FO4 output is byte-identical. For SK
        ' they return the homonymous SK bit, or 0 (safe no-op in SetFlagSF*) when SK has no equivalent
        ' (Hair is FO4-only).
        ShaderHelper.SetFlagSF1(shad, CastShadowsFlagValue(shad), Mat.CastShadows)
        ShaderHelper.SetFlagSF1(shad, HideSecretFlagValue(shad), Mat.HideSecret)
        ShaderHelper.SetFlagSF1(shad, DecalFlagValue(shad), Mat.Decal)
        ShaderHelper.SetFlagSF2(shad, NoFadeFlagValue(shad), Mat.DecalNoFade)
        ShaderHelper.SetFlagSF2(shad, ZBufferWriteFlagValue(shad), Mat.ZBufferWrite)
        ShaderHelper.SetFlagSF1(shad, ZBufferTestFlagValue(shad), Mat.ZBufferTest)
        ShaderHelper.SetFlagSF1(shad, RefractionFlagValue(shad), Mat.Refraction)
        ShaderHelper.SetFlagSF2(shad, AnisotropicLightingFlagValue(shad), Mat.AnisoLighting)
        ' Environment_Mapping, Glow_Map, Hair, Skin_Tint, Face y Eye_Environment_Mapping: EscribirTipoEnBloque (arriba), junto al tipo.

        If Not IsSkShader(shad) Then
            If Mat.Tessellate Then
                shad.ShaderFlags_F4SPF1 = shad.ShaderFlags_F4SPF1 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Tessellate
            Else
                shad.ShaderFlags_F4SPF1 = shad.ShaderFlags_F4SPF1 And Not NiflySharp.Enums.Fallout4ShaderPropertyFlags1.Tessellate
            End If
            ' F4SPF2 Alpha_Test: NO espejar acá Mat.AlphaTest. Está MEDIDO que este bit NO es función del
            ' material — hay ~11.000 shapes con NiAlphaProperty y SIN el bit, y en todo el juego + DLC el CK
            ' lo pone en UNA sola shape. Espejarlo incondicionalmente lo pone en 3465 shapes donde el CK no
            ' lo pone.
            ' El árbitro real es el flag de record ACBS\Diffuse Alpha Test, pero eso NO se decide acá: la lib
            ' sólo TRANSPORTA el HECHO del record vía NpcDiffuseAlphaTest. Sin informar (Nothing, todo consumidor que no
            ' sea NPC Manager: no hay record) = el bit del bloque queda como vino (censo del guardado: 37 shapes vanilla
            ' lo perdían); True / False = el hecho del record.
            ' Ley completa y evidencia: 40-bake-leyes-fo4.md §8.
            ' SET: el mismo escritor 0x1406EEA90 que pone el bloque 0x02EC (0x142169460(prop, 0x39, 1) @0x1406EEC1E): una sola sede,
            ' FaceGenAlphaWriterApplies, para sus dos efectos. CLEAR: ley del CK medida (el bit en 1 sola shape de todo FO4).
            If FaceGenAlphaWriterApplies() Then
                shad.ShaderFlags_F4SPF2 = shad.ShaderFlags_F4SPF2 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Alpha_Test
            ElseIf Me.NpcDiffuseAlphaTest.HasValue AndAlso Not Me.NpcDiffuseAlphaTest.Value Then
                shad.ShaderFlags_F4SPF2 = shad.ShaderFlags_F4SPF2 And Not NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Alpha_Test
            End If
            If Mat.SkewSpecularAlpha Then
                shad.ShaderFlags_F4SPF2 = shad.ShaderFlags_F4SPF2 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Skew_Specular_Alpha
            Else
                shad.ShaderFlags_F4SPF2 = shad.ShaderFlags_F4SPF2 And Not NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Skew_Specular_Alpha
            End If
        End If
        If IsNothing(shad.TextureSetRef) OrElse shad.TextureSetRef.Index = -1 Then
            ' A block without a texture set reads as a material with no texture; it gets one only when the material has a
            ' texture to write (census of the save on unedited vanilla NIFs: 14 FO4 blocks got an empty one).
            Dim texset1 As New BSShaderTextureSet With {.Textures = New List(Of NiString4)}
            WriteBgsmTexturesToTextureSet(Mat, texset1, IsSkShader(shad), envmapMaskPath)
            If texset1.Textures.Any(Function(t) Not String.IsNullOrEmpty(t?.Content)) Then
                shad.TextureSetRef = New NiBlockRef(Of BSShaderTextureSet) With {.Index = Nif.AddBlock(texset1)}
            End If
        Else
            Dim texset = CType(Nif.Blocks(shad.TextureSetRef.Index), BSShaderTextureSet)
            WriteBgsmTexturesToTextureSet(Mat, texset, IsSkShader(shad), envmapMaskPath)
        End If
        WriteAlphaPropertyToShape(shap, Nif, transcription)
    End Sub
    ''' <summary>
    ''' Sync a shader's NiString4 texture slot with a target content string. If the
    ''' slot is null (typical for in-memory cloned shaders that never went through
    ''' BeforeSync), allocate a new NiString4; otherwise just update its Content.
    ''' Used to deduplicate the 8 identical IsNothing/New/Else/Content blocks in
    ''' Save_To_Shader(BGEM) for SourceTexture, NormalTexture, GreyscaleTexture,
    ''' EnvMapTexture, EnvMaskTexture, LightingTexture, ReflectanceTexture and
    ''' EmitGradientTexture.
    ''' </summary>
    Private Shared Sub EnsureNiString4(ByRef target As NiString4, content As String)
        If target Is Nothing Then
            target = New NiString4(content)
        Else
            target.Content = content
        End If
    End Sub

    ''' <summary>The 9 texture-set strings this (lighting) material puts on a SKYRIM shader texture set: the same
    ''' writer as the NIF save path, so the slot mapping is the one the read uses. Nothing for an effect material.</summary>
    Friend Function SkyrimTextureSetSlots() As String()
        Dim bg = TryCast(Underlying_Material, BGSM)
        If bg Is Nothing Then Return Nothing
        Dim ts As New BSShaderTextureSet()
        WriteBgsmTexturesToTextureSet(bg, ts, True, "")
        Return ts.Textures.Select(Function(t) If(t?.Content, "")).ToArray()
    End Function

    ''' <summary>Pads a texture set to its full slot count (the same helper the save path uses).</summary>
    Friend Shared Sub EnsureTextureSetSlots(texset As BSShaderTextureSet)
        EnsureShaderTextureSetSlots(texset)
    End Sub

    ''' <summary>Sets or clears the Decal flag of a shader with the flag value of ITS game.</summary>
    Friend Shared Sub SetDecalFlag(shad As INiShader, value As Boolean)
        ShaderHelper.SetFlagSF1(shad, DecalFlagValue(shad), value)
    End Sub

    Private Shared Sub EnsureShaderTextureSetSlots(texset As BSShaderTextureSet)
        If IsNothing(texset) Then Exit Sub

        If IsNothing(texset.Textures) Then
            texset.Textures = New List(Of NiString4)
        End If

        While texset.Textures.Count < 8
            texset.Textures.Add(New NiString4 With {.Content = ""})
        End While

        For i As Integer = 0 To 7
            If IsNothing(texset.Textures(i)) Then
                texset.Textures(i) = New NiString4 With {.Content = ""}
            ElseIf IsNothing(texset.Textures(i).Content) Then
                texset.Textures(i).Content = ""
            End If
        Next
    End Sub

    Private Const textset_dDiffuseTexture As Integer = 0
    Private Const textset_NormalTexture As Integer = 1
    Private Const textset_GlowTexture As Integer = 2
    Private Const textset_DisplacementTexture As Integer = 3
    Private Const textset_EnvmapTexture As Integer = 4
    Private Const textset_FlowTexture As Integer = 5
    Private Const textset_LightingTexture As Integer = 6
    Private Const textset_SmoothSpecTextureAs As Integer = 7
    ''' <summary>SKYRIM SE'S SLOT 2 OF THE TEXTURE SET, ONE RULE for every reader and writer (dis-02): the light mask of the soft / rim light (the _sk of a skin, LightingTexture) on every material
    ''' but a glow map's, whose own texture it is (GlowTexture). SkyrimSE.exe: BSLightingShaderMaterialBase::OnLoadTextureSet <c>0x141523D20</c> loads slot 2 into [material+0x60], the light mask, for
    ''' every class (slots 0, 1, 2 and 7: <c>0x141523DC7..E0F</c>), without reading a flag; the Facegen class also into its subsurface [+0xB0] (<c>0x141526BAE</c>); only the Glowmap class keeps a
    ''' texture of its own for it. Whether the shader samples it is the flags' matter (soft / rim light), not the slot's.</summary>
    Private Shared Function Slot2IsLightMask(mat As BGSM) As Boolean
        Return Not mat.Glowmap
    End Function

    ''' <summary>The same rule for the code that writes slot 2 from a record (a TXST's TX03, skee's texture 3): the path goes where the engine loads it.</summary>
    Public Sub SetSkyrimSlot2(path As String)
        Dim mat = TryCast(Underlying_Material, BGSM)
        If mat Is Nothing Then Return
        PutSkyrimSlot2(mat, path)
    End Sub

    Private Shared Sub PutSkyrimSlot2(mat As BGSM, path As String)
        If Slot2IsLightMask(mat) Then
            mat.LightingTexture = path : mat.GlowTexture = ""
        Else
            mat.GlowTexture = path : mat.LightingTexture = ""
        End If
    End Sub

    ''' <summary>The path of slot 2, under the name the flag gives it. A material file saved by an older version of the app, or of Fallout 4, can carry it as GlowTexture without the flag: it is the
    ''' slot's when nothing samples a light mask (no soft / rim light, no face), as that version wrote it.</summary>
    Private Shared Function SkyrimSlot2(mat As BGSM) As String
        If Not Slot2IsLightMask(mat) Then Return mat.GlowTexture
        If String.IsNullOrEmpty(mat.LightingTexture) AndAlso Not (mat.SubsurfaceLighting OrElse mat.RimLighting OrElse mat.Facegen) Then Return mat.GlowTexture
        Return mat.LightingTexture
    End Function

    ''' <summary>The editor's two fields, GlowTexture and LightingTexture. In a Skyrim material both write the one slot, so a path typed in either is kept and saved, whatever the order it and the
    ''' Glow map flag are set in; a field written back with the value it shows changes nothing.</summary>
    Private Sub SetGlowOrLightMask(mat As BGSM, value As String, esElResplandor As Boolean)
        If Not _slot2OfSkyrim Then
            If esElResplandor Then mat.GlowTexture = value Else mat.LightingTexture = value
        ElseIf Not String.Equals(If(esElResplandor, mat.GlowTexture, mat.LightingTexture), value, StringComparison.Ordinal) Then
            PutSkyrimSlot2(mat, value)
        End If
    End Sub

    ''' <summary>Skyrim SE replaces a material's WHOLE texture set (a model's alternate textures, <c>0x1401EE24E..2B4</c>; the skin of a SkinTint geometry, <c>0x14021EED7..F10</c>): the eight
    ''' slots are <paramref name="paths"/>' and an empty path leaves its slot empty (SetTexture <c>0x14032D910</c> writes null), as the same slots of a NIF are read.</summary>
    Public Sub ReplaceSkyrimTextureSet(paths As IReadOnlyList(Of String))
        Dim mat = TryCast(Underlying_Material, BGSM)
        If mat Is Nothing OrElse paths Is Nothing Then Return
        Dim texset As New BSShaderTextureSet With {.Textures = paths.Select(Function(p) New NiString4 With {.Content = If(p, "")}).ToList()}
        ReadBgsmTexturesFromTextureSet(mat, texset, True, _EnvmapMaskPath)
        _slot2OfSkyrim = True
    End Sub

    ''' <summary>⛔ El parámetro NO es `isSSE`, y el nombre importa: lo que decide NO es
    ''' "¿el archivo es SSE?" sino "¿este shader habla el vocabulario de SKYRIM?" — verdadero para
    ''' Oldrim (stream 83) Y para SSE (stream 100). `Create_From_Shader` pasa
    ''' `IsSkShader(shad)`; `ReplaceSkyrimTextureSet`, que es de Skyrim SE, pasa True.
    ''' Con el eje equivocado, una malla de Oldrim se rutea con slots de Fallout 4: el `_sk` cae en
    ''' GlowTexture, el detail en GreyscaleTexture y el slot 6 (facetint) no se leía nunca. MEDIDO
    ''' con `Tools\SkFlagAxisProbe`. Ver [[31-sse-nif-le-stream83-eje-equivocado]].</summary>
    Private Shared Sub ReadBgsmTexturesFromTextureSet(mat As BGSM, texset As BSShaderTextureSet, isSkyrim As Boolean, ByRef envmapMaskPath As String)
        If IsNothing(mat) OrElse IsNothing(texset) Then Exit Sub

        EnsureShaderTextureSetSlots(texset)

        mat.DiffuseTexture = texset.Textures(textset_dDiffuseTexture).Content
        mat.NormalTexture = texset.Textures(textset_NormalTexture).Content
        ' Slot 3: FO4 = Greyscale palette (BodySlide GLMaterial.cpp:70, OutfitProject.cpp:2440, fo4_default.frag:15).
        ' SSE legacy kept on DisplacementTexture until evidence says otherwise.
        If isSkyrim Then
            mat.DisplacementTexture = texset.Textures(textset_DisplacementTexture).Content
        Else
            mat.GreyscaleTexture = texset.Textures(textset_DisplacementTexture).Content
        End If
        mat.EnvmapTexture = texset.Textures(textset_EnvmapTexture).Content
        ' Slot 5: FO4 = EnvMask (lives only in NIF texture set, not in BGSM binary).
        ' SSE legacy kept on FlowTexture.
        If isSkyrim Then
            mat.FlowTexture = texset.Textures(textset_FlowTexture).Content
        Else
            envmapMaskPath = texset.Textures(textset_FlowTexture).Content
        End If
        mat.SmoothSpecTexture = texset.Textures(textset_SmoothSpecTextureAs).Content

        ' Slot 2 (SSE): the light mask (the _sk of a skin) or the glow map, one rule: Slot2IsLightMask.
        Dim slot2 = texset.Textures(textset_GlowTexture).Content
        If isSkyrim Then
            PutSkyrimSlot2(mat, slot2)
        Else
            mat.GlowTexture = slot2
            ' Slot 6: FO4 has no sampler here; BGSM.LightingTexture is the 8th binary string,
            ' not slot 6. Do not cross-assign. SSE dual-purpose handled below.
        End If

        ' Slot 6 (SSE): its OWN field, InnerLayerTexture, always. nif.xml declares it the inner layer of a MultiLayerParallax;
        ' on a FaceTint head it is the facegen TINT MASK (the baked facetint _d) the engine's FaceTint technique samples over
        ' the diffuse - the same field. It is never slot 2's lightmask (LightingTexture): read there it was lost on save
        ' (census of the save on unedited vanilla NIFs: 150 MultiLayerParallax with soft / rim light lost it, 1 had it moved to
        ' slot 2). Vanilla SSE carriers: 3150 FaceTint, 662 MultiLayerParallax, 1 Default. FO4: untouched.
        If isSkyrim Then mat.InnerLayerTexture = texset.Textures(textset_LightingTexture).Content
    End Sub

    Private Shared Sub WriteBgsmTexturesToTextureSet(mat As BGSM, texset As BSShaderTextureSet, isSkyrim As Boolean, envmapMaskPath As String)
        If IsNothing(mat) OrElse IsNothing(texset) Then Exit Sub

        EnsureShaderTextureSetSlots(texset)

        texset.Textures(textset_dDiffuseTexture).Content = mat.DiffuseTexture
        texset.Textures(textset_NormalTexture).Content = mat.NormalTexture
        ' Slot 3: FO4 = Greyscale palette (BodySlide GLMaterial.cpp:70, OutfitProject.cpp:2440, fo4_default.frag:15).
        ' SSE legacy kept on DisplacementTexture until evidence says otherwise.
        If isSkyrim Then
            texset.Textures(textset_DisplacementTexture).Content = mat.DisplacementTexture
        Else
            texset.Textures(textset_DisplacementTexture).Content = mat.GreyscaleTexture
        End If
        texset.Textures(textset_EnvmapTexture).Content = mat.EnvmapTexture
        ' Slot 5: FO4 = EnvMask (runtime path, no BGSM binary field).
        ' SSE legacy writes FlowTexture here.
        If isSkyrim Then
            texset.Textures(textset_FlowTexture).Content = mat.FlowTexture
        Else
            texset.Textures(textset_FlowTexture).Content = If(envmapMaskPath, "")
        End If
        texset.Textures(textset_SmoothSpecTextureAs).Content = mat.SmoothSpecTexture

        ' Slot 2 (SSE): mirror the read, the same rule (Slot2IsLightMask).
        texset.Textures(textset_GlowTexture).Content = If(isSkyrim, SkyrimSlot2(mat), mat.GlowTexture)
        ' Slot 6: SSE = InnerLayerTexture, mirror of the read. FO4 has no sampler here, so it is cleared explicitly: without this,
        ' reusing a texset from an SSE source NIF on a FO4 save would leave stale data behind.
        texset.Textures(textset_LightingTexture).Content = If(isSkyrim, mat.InnerLayerTexture, "")

    End Sub
    ''' <param name="vacioSinAplicar">Ola 7h round 4e (re27 1, re28 2): a 0-byte file leaves the material cache entry's BSShaderData null
    ''' (LoadMaterialFile returns 0 without copying). The NIF's per-geometry loader (0x1421769E0: stack BSShaderData 0x142176A55 ->
    ''' LoadMaterialFile 0x142176A6E -> ApplyMaterialData(geom, false) 0x142176A82; its twin 0x142171420) and F4EE's overlay loader
    ''' (OverlayInterface.cpp:177-179) apply that stack BSShaderData's ctor values - the default, the one owner for shapes and layers.
    ''' True only for a MATERIAL SWAP: 0x140256390 calls 0x1417A9B50 directly and with a null entry (0x1402565D4..5D7) applies nothing,
    ''' the shape keeps what it had.</param>
    Public Sub Deserialize(Memory As Byte(), type As Type, shap As INiShape, Nif As Nifcontent_Class_Manolo,
                           Optional engineApplyArg3 As Boolean = False, Optional vacioSinAplicar As Boolean = False)
        ' pre-S7 (7-dic): every field back to a new instance's (EstadoLimpio; it replaced the partial reset of the file's fields that was here)
        EstadoLimpio()
        _applyArg3 = engineApplyArg3
        _nifIsFo4 = Nif IsNot Nothing AndAlso Nif.Header IsNot Nothing AndAlso Nif.Header.Version.IsFO4
        ' LA SIEMBRA DEL BIT VA PRIMERO, ANTES DE TODO `Exit Sub`/`Return` DE ESTE METODO.
        ' Este dato NO viene del payload del material: viene del SHADER DEL NIF. Ponerlo despues de un
        ' early-return lo convierte en un LECTOR CON GUARDA contra un ESCRITOR SIN GUARDA
        ' (`Save_To_Shader` escribe el bit SIEMPRE), y esa asimetria no deja el valor viejo: lo APAGA.
        ' Los dos caminos concretos que lo saltean:
        '   1. `Memory.Length = 0` — material presente pero vacio.
        '   2. el guard de payload JSON de mas abajo: los 5 BGEM vanilla de `Fallout4 - Startup.ba2`
        '      estan guardados como texto JSON. Entraban al guard, salian por su `Return` con
        '      `_castShadowsDelNif` en su default False, y el export de escena —que en FO4 transcribe
        '      TODA shape— les borraba el bit 9 que el NIF traia encendido.
        ' Es la misma clase de defecto que este archivo ya documenta para los tres campos de alpha,
        ' vuelta a aparecer por otra puerta. Ver 00-reglas-paridad-canonica-como-no-cagarla.
        Dim shadCast = Nif?.GetShader(shap)
        _slot2OfSkyrim = shadCast IsNot Nothing AndAlso IsSkShader(shadCast)
        If shadCast IsNot Nothing Then
            _castShadowsDelNif = ShaderHelper.HasFlagSF1(shadCast, CastShadowsFlagValue(shadCast))
#If DEBUG Then
            ' ShadowGate full ([castshadows-rt] on the BGEM subject, ola 8): the old defect - the bit left at its default False.
            If Fo4GBufferConstants.GateMutantOn("bgem-castshadows-unread") Then _castShadowsDelNif = False
#End If
            ' MISMA REGLA QUE EL BIT DE ARRIBA, Y POR LA MISMA RAZON: este dato sale del SHADER DEL NIF,
            ' no del payload, asi que va ANTES de todo early-return. El motor nunca lo pisa desde el
            ' material (ver el doc de _NifEyeEnvironmentMapping), o sea que el NIF es su unica sede.
            _NifEyeEnvironmentMapping = ShaderHelper.HasFlagSF1(shadCast, EyeEnvironmentMappingFlagValue(shadCast))
            ' Y el Shader Type del bloque, por lo mismo: es el respaldo del duenio cuando el archivo no se aplica (Skyrim; o un payload
            ' vacio sobre un wrapper que YA era BGSM: uno nuevo es BGEM por defecto y da Default por esa rama) y no viene del payload
            ' (TipoDelBloque).
            Dim bslspCast = TryCast(shadCast, BSLightingShaderProperty)
            If bslspCast IsNot Nothing Then _NifShaderType = bslspCast.ShaderType_SK_FO4
        End If
        ' Se llego aca ⇒ el property NOMBRA un archivo de material, que es exactamente el disparador del aplicador por
        ' geometria (0x1421769E0 / 0x142171420). Va antes de los early-returns por lo mismo: un .bgem guardado como JSON o un
        ' archivo vacio son igual de "material aplicado" para el motor.
        _MaterialFileApplied = True
        If Memory.Length = 0 AndAlso vacioSinAplicar Then Exit Sub
        ' Step 1: seed the three independent alpha fields from the NIF's NiAlphaProperty.
        ' Required so the Unknown branch below can preserve the NIF state (BGSM Unknown can't
        ' carry the alpha state independently — the byte tuple is hardcoded to (0,6,7) by ME).
        ApplyAlphaPropertyFromNif(shap, Nif)
        ' (El bit Cast_Shadows se sembro AL TOPE del metodo, antes de los early-returns: ver el bloque
        ' de arriba. Cuando el shader nombra un .bgem/.bgsm, GetRelatedMaterial llama ACA y NUNCA a
        ' Create_From_Shader, asi que sembrarlo solo alla no alcanzaba; y el .bgem no tiene el campo,
        ' con lo cual el bit del NIF es su UNICA sede.)
        ' Step 2: read the payload as the engine does (MaterialFileReader: binary or JSON - the 5 vanilla BGEM of
        ' Fallout4 - Startup.ba2 are JSON and win over their binary twins - and a blend pair MaterialLib cannot
        ' represent kept raw). Reassigns Underlying_Material: only the three private backing fields of Step 1 survive.
        Dim lectura = MaterialFileReader.Leer(Memory, type)
        Underlying_Material = lectura.Material
        _fileBlendRaw = lectura.BlendCrudo
        _materialPayloadApplied = True
        _payloadIlegible = If(Memory.Length = 0, "a 0-byte file", lectura.Ilegible)
        _tipoIncorrecto = lectura.TipoIncorrecto
        _tipoIncorrectoValor = lectura.TipoIncorrectoValor
        _texturasDesbordadas = lectura.TexturasDesbordadas
        _coloresArchivo = lectura.Colores
        _flotantesDeColor = lectura.FlotantesDeColor
        _rutasDelJson = lectura.EsJson
        ' Step 3: apply the canonical-vs-Unknown rule to the EDITABLE/WRITER fields:
        '   - Canonical (None/Standard/Additive/Multiplicative): BGSM wins. Overwrite the three
        '     fields with the canonical tuple (discards what Step 1 read from the NIF).
        '   - Unknown = the file bytes are exactly (0,6,7) (MaterialLib throws on any other unknown tuple,
        '     BaseMaterialFile.cs:363-387). The three fields keep the NIF state so a Save round-trips the
        '     NIF and the BGSM verbatim.
        ' What the ENGINE renders is NOT these fields: see ResolveEngineAlpha (the BGSM overrides the NIF
        ' alpha property, byte0 = blend, Fallout4.exe 0x1421718BD..19EE). The renderer reads that function.
        Dim mode = Underlying_Material.AlphaBlendMode
        If _fileBlendRaw IsNot Nothing Then
            ' The file's own pair (not one of MaterialLib's tuples): the engine copies it as it is.
            _suppressAutoPromotion = True
            Try
                _alphaBlendEnabled = _fileBlendRaw.Blend.Byte0
                _blendFunctionSource = _fileBlendRaw.Blend.Src
                _blendFunctionDest = _fileBlendRaw.Blend.Dst
            Finally
                _suppressAutoPromotion = False
            End Try
        ElseIf mode <> AlphaBlendModeType.Unknown Then
            Dim t = CanonicalTuple(mode)
            _suppressAutoPromotion = True
            Try
                _alphaBlendEnabled = t.Enabled
                _blendFunctionSource = t.Src
                _blendFunctionDest = t.Dst
            Finally
                _suppressAutoPromotion = False
            End Try
        End If
        ' (El Shader Type del bloque se sembro AL TOPE del metodo, con el bit 17: ver arriba. Con archivo FO4 el tipo es la cascada,
        ' NifShaderType.)
        ' NOTE: ClearDirty() is NOT called here. The single snapshot is taken by the caller
        ' Deserialize(Diccionario,...) AFTER it loads the sidecar, so the sidecar-sourced
        ' _EnvmapMaskPath/flow/lighting state is part of the clean baseline (was a double
        ' ClearDirty before). Direct callers of this byte overload would need to ClearDirty
        ' themselves — but no external caller uses it (all go through the Diccionario overload).
    End Sub

    Public Sub Deserialize(Diccionario As String, type As Type, shap As INiShape, Nif As Nifcontent_Class_Manolo,
                           Optional engineApplyArg3 As Boolean = False, Optional vacioSinAplicar As Boolean = False)
        ' A file not in the data reads as no bytes here, but the engine does not apply it (LoadMaterialFile returns 1: the stream does not
        ' open, 0x1416A6E50 -> 0x1416A7150; re27 1): only a file that exists takes the 0-byte rule.
        Dim existe = MaterialResolver.IsMaterialFileResolvable(Diccionario)
        Deserialize(FilesDictionary_class.GetBytes(Diccionario), type, shap, Nif, engineApplyArg3, vacioSinAplicar OrElse Not existe)
        ResolveSidecarJson(Diccionario, type)
        ' Fresh load (including sidecar) → clean state.
        ClearDirty()
    End Sub

    ''' <summary>Byte-source overload that mirrors <see cref="Deserialize(String, Type, INiShape, Nifcontent_Class_Manolo)"/>
    ''' exactly: deserialize from the already-fetched <paramref name="memory"/> bytes, then resolve the
    ''' `&lt;file&gt;.bgsm.json` / `.bgem.json` sidecar via <paramref name="diccionarioForSidecar"/>, then
    ''' ClearDirty. Lets a caller that has already located the dictionary entry pass the bytes directly
    ''' (avoiding a redundant dictionary lookup) without dropping the sidecar. The extra String parameter
    ''' disambiguates this from the <c>(Byte(), Type, …)</c> overload.</summary>
    Public Sub Deserialize(memory As Byte(), diccionarioForSidecar As String, type As Type, shap As INiShape, Nif As Nifcontent_Class_Manolo,
                           Optional engineApplyArg3 As Boolean = False, Optional vacioSinAplicar As Boolean = False)
        Deserialize(memory, type, shap, Nif, engineApplyArg3, vacioSinAplicar)
        ResolveSidecarJson(diccionarioForSidecar, type)
        ' Fresh load (including sidecar) → clean state.
        ClearDirty()
    End Sub

    ''' <summary>Resolve the `&lt;file&gt;.bgsm.json` (or `.bgem.json`) sidecar that lives next to the
    ''' material, resolvable via FilesDictionary the same way (loose or BA2/BSA). Carries fields the
    ''' binary BGSM/BGEM cannot persist — today: envmapMaskTexture for BGSM, plus the Skyrim-container
    ''' flow/lighting textures. Missing or invalid sidecar is silent (regla Q3=a): _EnvmapMaskPath stays "".
    ''' Extracted verbatim from the Diccionario overload so both byte and string entry points share it.</summary>
    Private Sub ResolveSidecarJson(diccionario As String, type As Type)
        Try
            Dim sidecarKey = diccionario & ".json"
            Dim sidecarBytes = FilesDictionary_class.GetBytes(sidecarKey)
            If sidecarBytes IsNot Nothing AndAlso sidecarBytes.Length > 0 Then
                Try
                    Using doc = JsonDocument.Parse(sidecarBytes, New JsonDocumentOptions With {.CommentHandling = JsonCommentHandling.Skip, .AllowTrailingCommas = True})
                        Dim root = doc.RootElement
                        If type Is GetType(BGSM) Then
                            Dim envmask As JsonElement = Nothing
                            If root.TryGetProperty("envmapMaskTexture", envmask) AndAlso envmask.ValueKind = JsonValueKind.String Then
                                _EnvmapMaskPath = If(envmask.GetString(), "")
                            End If
                            ' Skyrim container (option (b)): the v2 binary has no slot for the SSE
                            ' flow (slot 5) / lighting (slot 6) textures, so they live in the sidecar.
                            ' Only present when non-empty; absent key leaves the field as deserialized.
                            Dim bgsm = TryCast(Underlying_Material, BGSM)
                            If bgsm IsNot Nothing Then
                                Dim flow As JsonElement = Nothing
                                If root.TryGetProperty("flowTexture", flow) AndAlso flow.ValueKind = JsonValueKind.String Then
                                    bgsm.FlowTexture = If(flow.GetString(), "")
                                End If
                                Dim lighting As JsonElement = Nothing
                                If root.TryGetProperty("lightingTexture", lighting) AndAlso lighting.ValueKind = JsonValueKind.String Then
                                    bgsm.LightingTexture = If(lighting.GetString(), "")
                                End If
                            End If
                        End If
                    End Using
                Catch jsonEx As Exception
                    ' Q3=a: ignore invalid JSON silently.
                End Try
            End If
        Catch ex As Exception
            ' Q3=a: any failure (read, dictionary miss, etc.) is silent.
        End Try
    End Sub

    ''' <summary>The encoding of a material's write: the one `New BinaryWriter(stream)` builds (no BOM, throws on an invalid string).
    ''' SerializarMaterial and MaterialFileReader's noting writer share it: the same bytes.</summary>
    Friend Shared ReadOnly CodificacionDelEscritor As New System.Text.UTF8Encoding(False, True)

    ''' <summary>Serializa un material .bgsm/.bgem al stream que abrió <c>EscrituraEnElLugar</c>, SIN
    ''' cerrarlo. ⛔ ESTA ES LA UNICA CASA DE ESTA LEY: vive acá, en la librería base, porque la usan los
    ''' DOS caminos que escriben materiales — el guardado del editor (<see cref="Save_To_Bgsm"/> /
    ''' <see cref="Save_To_Bgem"/>, acá al lado) y el clone de Wardrobe Manager
    ''' (<c>Clone_Materials_class.CommitMaterialJobs</c>, que no puede tener la suya porque entonces
    ''' habría dos). WM referencia esta librería; al revés no se puede.
    ''' <para>⛔ POR QUÉ NO SE LLAMA A <c>BaseMaterialFile.Save(FileStream)</c>, que sería lo obvio. Ese
    ''' método es de MaterialLib (árbol de un tercero, <c>Material-Editor-master</c>) y hace:</para>
    ''' <code>using BinaryWriter writer = new(file);   // BaseMaterialFile.cs:312 — sin leaveOpen</code>
    ''' <para>o sea CIERRA el FileStream que no es suyo. Medido: después de <c>material.Save(fs)</c>,
    ''' <c>fs.CanWrite = False</c>. Es el mismo defecto que se llevó puesta la app en
    ''' <c>OSD_Class.Save_As</c>. Con la guarda del contrato en <c>EscribirNucleo</c> (que exige que el
    ''' cuerpo escriba y NO cierre) pasaría a tirar en CADA guardado de material.</para>
    ''' <para>⛔ NO se arregla en MaterialLib: es un tercero, y actualizarlo mueve las citas de todo el
    ''' que lo referencia. Se entra por <c>Serialize(BinaryWriter)</c>, que es público y es exactamente lo
    ''' que <c>Save</c> hace adentro — sin el <c>using</c> que cierra.</para>
    ''' <para>⛔ SEGUNDO DEFECTO QUE ESTO CIERRA: <c>Save</c> devuelve <c>Boolean</c> y se traga la
    ''' excepción (<c>catch { return false; }</c>, BaseMaterialFile.cs:310-323), y los llamadores
    ''' DESCARTABAN ese retorno — una serialización fallida dejaba el destino truncado y reportaba éxito.
    ''' Llamando a <c>Serialize</c> derecho, la excepción sale y la ley de escritura hace lo suyo. Es la
    ''' misma razón por la que <c>NifContent_Class.Save_As_Manolo</c> mira el código de retorno ADENTRO
    ''' del cuerpo.</para></summary>
    Public Shared Sub SerializarMaterial(material As BaseMaterialFile, fs As Stream)
        If material Is Nothing Then Throw New ArgumentNullException(NameOf(material))
        If fs Is Nothing Then Throw New ArgumentNullException(NameOf(fs))
        ' `UTF8Encoding(False, True)` es EXACTAMENTE lo que construye `New BinaryWriter(stream)` de un
        ' parámetro — que es lo que usaba `Save` —, así que los bytes emitidos no se mueven. NO se pone
        ' `Encoding.UTF8`: ése lleva preámbulo BOM y fallback de reemplazo en vez de tirar, o sea otra
        ' política ante un string inválido.
        Using w As New BinaryWriter(fs, CodificacionDelEscritor, leaveOpen:=True)
            material.Serialize(w)
            w.Flush()
        End Using
    End Sub

    ''' <summary>Serialize the underlying BGSM to disk and write a `.bgsm.json` sidecar
    ''' next to it carrying the envmapMaskTexture path (which the BGSM binary cannot
    ''' persist). If _EnvmapMaskPath is empty, no sidecar is written and any existing
    ''' loose sidecar is removed so stale state doesn't survive.
    ''' <para>⛔ VA POR <c>GuardarConCopia</c>, NO POR <c>Escribir</c>, y el motivo es el LLAMADOR (censo:
    ''' los dos únicos son <c>Editor_Form.ButtonMatSave_Click</c> y <c>ButtonMatSaveAs_Click</c>): es un
    ''' archivo por click del usuario, a una ruta que él eligió, y pisa un suelto YA INSTALADO bajo el
    ''' Data del juego (<c>Directorios.Fallout4data</c> = <c>Config_App.Current.FO4EDataPath</c>) que
    ''' esta app no produjo y no puede regenerar. Es el mismo reparto que ya aplica
    ''' <c>NifContent_Class.Save_As_Manolo_ConCopia</c> frente a <c>Save_As_Manolo</c>. El camino
    ''' REGENERABLE de materiales es el clone (<c>WriteMaterialJob</c> → <c>Escribir</c>), y por eso la
    ''' palabra "materiales" en el docstring de <c>Escribir</c> se refiere a AQUEL, no a éste.</para>
    ''' <para>⛔ Y NO <c>File.Open(FileMode.Create)</c>, que es lo que había: CREATE_ALWAYS sobre un
    ''' destino con FILE_ATTRIBUTE_HIDDEN devuelve ERROR_ACCESS_DENIED (medido: las tres primitivas
    ''' —<c>File.Open(Create)</c>, <c>WriteAllText</c>, <c>WriteAllBytes</c>— tiran
    ''' <c>UnauthorizedAccessException</c>; <c>OpenOrCreate</c>+<c>SetLength(0)</c> escribe y CONSERVA el
    ''' atributo), y bajo Mod Organizer / Vortex un archivo nuevo o borrado rompe el VFS y el hardlink.
    ''' Ver la cabecera de <c>EscrituraEnElLugar</c>, que es la única casa de esa ley.</para></summary>
    Public Sub Save_To_Bgsm(filePath As String)
        Dim bgsm = TryCast(Underlying_Material, BGSM)
        If bgsm Is Nothing Then
            Throw New InvalidOperationException("Save_To_Bgsm: Underlying_Material is not a BGSM (" & Underlying_Material?.GetType().Name & ")")
        End If
        ' ⛔ EL .bgsm Y SU SIDECAR SON UN LOTE DE DOS, NO DOS GUARDADOS SEGUIDOS. El docstring de
        ' `WriteMaterialSidecar` ya nombraba el dano exacto -el .bgsm restaurado (viejo) al lado de un
        ' .json nuevo, un par inconsistente que ningun lector puede detectar- y creia cerrarlo haciendo
        ' que los dos fueran por la misma ley. NO alcanzaba: `GuardarConCopia` restaura CADA archivo
        ' por su cuenta, asi que el binario podia quedar CONFIRMADO y el sidecar fallar despues. El par
        ' mixto seguia siendo posible, y es el peor modo porque cada mitad se ve valida por separado.
        ' Con el lote, si CUALQUIERA de las dos etapas falla se restauran las anteriores en orden
        ' inverso: el par queda CONSISTENTE-VIEJO y el estado mixto deja de existir.
        Using lote = BSA_BA2_Library_DLL.EscrituraEnElLugar.NuevoLote()
            lote.Guardar(filePath, Sub(fs) MaterialFileReader.Escribir(bgsm, _fileBlendRaw, fs, _flotantesDeColor, _rutasDelJson))
            ' Sidecar carries fields the v2 binary cannot persist: the runtime envmap-mask path
            ' (NIF slot 5, FO4) plus the Skyrim-container (option (b)) flow (slot 5) / lighting
            ' (slot 6) textures. Each key is written only when non-empty.
            WriteMaterialSidecar(filePath, _EnvmapMaskPath, bgsm.FlowTexture, bgsm.LightingTexture, lote)
            lote.Confirmar()
        End Using
        ' Just persisted to disk → state in memory matches the file → clean.
        ClearDirty()
    End Sub

    ''' <summary>Serialize the underlying BGEM to disk. BGEM has a native envmapMaskTexture
    ''' field, so no sidecar is required — mirrors Save_To_Bgsm for symmetry (misma ley de escritura y
    ''' mismo motivo: ver <see cref="Save_To_Bgsm"/>).</summary>
    Public Sub Save_To_Bgem(filePath As String)
        Dim bgem = TryCast(Underlying_Material, BGEM)
        If bgem Is Nothing Then
            Throw New InvalidOperationException("Save_To_Bgem: Underlying_Material is not a BGEM (" & Underlying_Material?.GetType().Name & ")")
        End If
        BSA_BA2_Library_DLL.EscrituraEnElLugar.GuardarConCopia(filePath, Sub(fs) MaterialFileReader.Escribir(bgem, _fileBlendRaw, fs, _flotantesDeColor, _rutasDelJson))
        ClearDirty()
    End Sub

    ''' <summary>⛔ EL SIDECAR VA POR LA MISMA LEY QUE EL .bgsm, y eso es deliberado: son las DOS MITADES
    ''' DE UN ARTEFACTO. Si el binario tuviera red y el sidecar no, un guardado que falla a la mitad
    ''' dejaría el .bgsm restaurado (viejo) al lado de un .json nuevo — un par inconsistente que ningún
    ''' lector puede detectar, porque cada archivo por separado se ve válido.
    ''' <para>⛔ Y NO <c>File.WriteAllText</c>, que es lo que había: pide CREATE_ALWAYS igual que el
    ''' <c>File.Open(FileMode.Create)</c> del binario, y sobre un destino OCULTO devuelve ACCESS_DENIED
    ''' (medido). El sidecar vive AL LADO del material, o sea en el mismo Data bajo gestor de mods.</para>
    ''' <para>⚠️ HUECO DECLARADO, y se dice en vez de taparlo: el <c>File.Delete</c> de abajo —borrar un
    ''' sidecar que quedó sin contenido— NO pasa por la ley y NO está medido contra usvfs. La cabecera de
    ''' <c>EscrituraEnElLugar</c> prohíbe el Delete+Create (que rompe VFS y hardlink), no el Delete solo;
    ''' qué hace MO2 con un <c>DeleteFile</c> sobre un archivo del mod no está medido en este árbol. Se
    ''' deja como está hasta que alguien lo mida, y la medición va ACÁ.</para></summary>
    Private Shared Sub WriteMaterialSidecar(materialPath As String, envmapMask As String, flowTexture As String,
                                            lightingTexture As String,
                                            lote As BSA_BA2_Library_DLL.EscrituraEnElLugar.LoteConCopias)
        Dim sidecarPath = materialPath & ".json"
        Dim payload As New Dictionary(Of String, String)
        If Not String.IsNullOrEmpty(envmapMask) Then payload("envmapMaskTexture") = envmapMask
        If Not String.IsNullOrEmpty(flowTexture) Then payload("flowTexture") = flowTexture
        If Not String.IsNullOrEmpty(lightingTexture) Then payload("lightingTexture") = lightingTexture
        If payload.Count = 0 Then
            ' Nothing to persist — remove a previous sidecar so we don't leak stale state.
            ' ⛔⛔ BORRADO COMO ETAPA DEL LOTE, y el `Catch` tragon SE FUE. Era un `File.Delete` crudo con
            ' `Catch: ignore`: dos agujeros a la vez. (1) SIN VUELTA — si una etapa posterior del lote
            ' fallaba, el `.bgsm` volvia a su version anterior y este sidecar quedaba borrado igual, o sea
            ' el par material+sidecar terminaba MEZCLADO, que es justo lo que el lote existe para impedir.
            ' (2) MUDO — un borrado que no se puede hacer (archivo tomado, solo lectura) se tragaba, y el
            ' sidecar rancio sobrevivia diciendo cosas que el material ya no dice; el propio docstring de
            ' este metodo lo declaraba "hueco".
            ' Ahora `BorrarDelLote` respalda antes de borrar y el rollback lo recrea con sus atributos; sin
            ' lote sigue siendo best-effort, que es la conducta que tenia.
            ' ⚠️ La nota usvfs se conserva: bajo MO2 el borrado lo ve el VFS, no hay que hacer nada especial.
            BSA_BA2_Library_DLL.EscrituraEnElLugar.BorrarDelLote(sidecarPath, lote)
            Return
        End If
        Dim opts = New JsonSerializerOptions With {.WriteIndented = True}
        ' Los bytes se arman ENTEROS antes de tocar el disco: si el serializador tirara, el destino no se
        ' llegó a abrir y queda intacto. (`EscribirNucleo` trunca ANTES de correr el cuerpo.)
        Dim bytes = Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, opts))
        ' ⛔ ETAPA DEL LOTE, no un guardado propio: si esta escritura falla, el lote deshace el .bgsm
        ' que ya se escribio y el par queda consistente-viejo. Ver el ⛔ de `Save_To_Bgsm`.
        lote.Guardar(sidecarPath, Sub(fs) fs.Write(bytes, 0, bytes.Length))
    End Sub

    ' MaterialLib stores BGSM/BGEM colors as RGB-only uint values: 0x00RRGGBB.
    ' Alpha belongs either to UI-only System.Drawing.Color, NIF Color4, or a
    ' separate material field such as BGEM.Alpha. Do not treat material uints as ARGB.
    Private Shared Function MaterialRgbToColor(rgb As UInteger, Optional alpha As Integer = 255) As Color
        rgb = rgb And &HFFFFFFUI
        Dim r = ((rgb >> 16) And &HFF)
        Dim g = ((rgb >> 8) And &HFF)
        Dim b = (rgb And &HFF)
        Return System.Drawing.Color.FromArgb(ClampByte(alpha), r, g, b)
    End Function

    Private Shared Function ColorToMaterialRgb(c As Color) As UInteger
        Return CType((CUInt(c.R) << 16) Or (CUInt(c.G) << 8) Or CUInt(c.B), UInteger)
    End Function

    ''' <summary>The Backlight Power a Fallout 4 engine reads from an inline block: only with Rimlight Power FLT_MAX or NaN, else 0
    ''' (LoadBinary 0x1421CE98A..9B8; nif.xml serialises the field under the same condition, so for a block read from disk it is
    ''' the stored value). Applied once at read: from here on the material has the .bgsm law (backlight = power).</summary>
    Private Shared Function Fo4NifBacklightPower(shad As BSLightingShaderProperty) As Single
        Dim rim = shad.RimlightPower
        Return If(rim = Single.MaxValue OrElse Single.IsNaN(rim), shad.BacklightPower, 0.0F)
    End Function

    Private Shared Function MaterialRgbToNifColor3(rgb As UInteger, Optional scale As Single = 1.0F) As NiflySharp.Structs.Color3
        rgb = rgb And &HFFFFFFUI
        Dim r = ((rgb >> 16) And &HFF)
        Dim g = ((rgb >> 8) And &HFF)
        Dim b = (rgb And &HFF)
        ' scale se aplica EN FLOAT (post /255) a propósito: el dominio del NIF Color3 no está acotado a
        ' 1.0, mientras que el storage del material es de 3 BYTES (0..255) — escalar antes de dividir
        ' clamparía a 1.0 y perdería el exceso. Ver TintColorScale.
        Return New Color3(CSng(r / 255) * scale, CSng(g / 255) * scale, CSng(b / 255) * scale)
    End Function

    Private Shared Function MaterialRgbToNifColor4(rgb As UInteger, alpha As Single) As NiflySharp.Structs.Color4
        rgb = rgb And &HFFFFFFUI
        Dim r = ((rgb >> 16) And &HFF)
        Dim g = ((rgb >> 8) And &HFF)
        Dim b = (rgb And &HFF)
        Return New Color4(r / 255, g / 255, b / 255, Math.Min(1.0F, Math.Max(0.0F, alpha)))
    End Function
    Private Shared Function ClampByte(value As Single) As Integer
        If value > Integer.MaxValue Then Return 255
        If value < Integer.MinValue Then Return 0
        Return Math.Min(255, Math.Max(0, CInt(value)))
    End Function
    Private Shared Function NifColor3ToMaterialRgb(color As NiflySharp.Structs.Color3) As UInteger
        Return CType((CUInt(ClampByte(color.R * 255)) << 16) Or
                     (CUInt(ClampByte(color.G * 255)) << 8) Or
                     CUInt(ClampByte(color.B * 255)), UInteger)
    End Function

    Private Shared Function NifColor4ToMaterialRgb(color As NiflySharp.Structs.Color4) As UInteger
        Return CType((CUInt(ClampByte(color.R * 255)) << 16) Or
                     (CUInt(ClampByte(color.G * 255)) << 8) Or
                     CUInt(ClampByte(color.B * 255)), UInteger)
    End Function

    ''' <summary>The Color3 the save writes for a material colour. The material stores 3 bytes, the NIF a float per channel: when
    ''' reading the block's current colour gives the material's bytes, nobody changed it and the block keeps its exact value (a
    ''' rewrite would re-quantise it, and cut a component above 1 to 1 - census of the save on unedited vanilla NIFs). Otherwise
    ''' the material's colour. Only with scale 1: with another scale read and write are not inverse.
    ''' <para>keepBlock False - a transcription (bake / export): the material was NOT read from this block, it is the resolved
    ''' one - writes the material's colour always, the closed bake's bytes.</para></summary>
    Private Shared Function NifColor3ForSave(current As NiflySharp.Structs.Color3, rgb As UInteger, Optional scale As Single = 1.0F,
                                             Optional keepBlock As Boolean = True) As NiflySharp.Structs.Color3
        If keepBlock AndAlso scale = 1.0F AndAlso NifColor3ToMaterialRgb(current) = (rgb And &HFFFFFFUI) Then Return current
        Return MaterialRgbToNifColor3(rgb, scale)
    End Function

    ''' <summary><see cref="NifColor3ForSave"/> for a Color4: the same rule on R, G, B; the alpha is the caller's.</summary>
    Private Shared Function NifColor4ForSave(current As NiflySharp.Structs.Color4, rgb As UInteger, alpha As Single,
                                             Optional keepBlock As Boolean = True) As NiflySharp.Structs.Color4
        If keepBlock AndAlso NifColor4ToMaterialRgb(current) = (rgb And &HFFFFFFUI) Then Return New NiflySharp.Structs.Color4(current.R, current.G, current.B, alpha)
        Dim c = MaterialRgbToNifColor3(rgb)
        Return New NiflySharp.Structs.Color4(c.R, c.G, c.B, alpha)
    End Function

    ''' <summary>The base colour of an effect as the floats of its <paramref name="block"/> say, while the material still has the block's (<see cref="NifColor4ForSave"/>'s rule); else the material's. The material's 8 bits cut a
    ''' component below 0 to 0, and there is such a file: ashexp01.nif of Skyrim SE, -0.51.</summary>
    Friend Function BaseColorOfTheBlock(block As NiflySharp.Blocks.BSEffectShaderProperty) As OpenTK.Mathematics.Vector3
        Dim c = NifColor4ForSave(block.BaseColor, DirectCast(Underlying_Material, BGEM).BaseColor, 1.0F)
        Return New OpenTK.Mathematics.Vector3(c.R, c.G, c.B)
    End Function

    ' Dominio representable del par Smoothness (FO4) <-> Glossiness (SSE) = exp2(Smoothness*10+1) y su
    ' inversa. OJO: aca NO hay oraculo de motor -- Skyrim no tiene campo Smoothness ni FO4 tiene
    ' Glossiness, o sea esta conversion es transporte NUESTRO entre juegos, no una ley de ninguno.
    ' El exponente se acota a [1, 127]:
    '   1   = Smoothness 0 -> Glossiness 2, que es EXACTAMENTE el piso que la inversa ya asumia
    '         (el viejo Math.Max(Glossiness, 2.0)); asi las dos guardas quedan simetricas.
    '   127 = el ultimo 2^n que entra en un Single (2^127 = 1,70e38 < Single.MaxValue = 3,40e38).
    ' POR QUE HACE FALTA (medido 2026-08-05): CSng NO tira OverflowException con un Double fuera de
    ' rango, devuelve +Infinity. Sin este clamp, un Smoothness > 12,7 escribia 0x7F800000 en el campo
    ' Glossiness del NIF SSE sin avisar (12,8 -> Inf; el outfit que lo destapo traia Smoothness = 80),
    ' y al releerlo daba Smoothness = Inf -> roughness = -Inf -> r2 = Inf -> Inf/(Inf+0,09) = NaN en el
    ' Oren-Nayar de los dos fragments (que quedaron SIN clamp a proposito, por fidelidad al motor).
    ' POR QUE NO SE ACOTA A [0,1]: 90 de los 6616 BGSM vanilla traen Smoothness > 1 (hasta 10, el
    ' MirelurkHunterLegendary). Con [1,127] todo lo vanilla hace round-trip intacto y solo se fija lo
    ' mal autorado; con [0,1] se perderian esos 90 en cada conversion FO4->SSE.
    Private Const SseGlossinessExponentMin As Double = 1.0
    Private Const SseGlossinessExponentMax As Double = 127.0

    Private Shared Function SmoothnessToSseGlossiness(smoothness As Single) As Single
        Dim expo = CDbl(smoothness) * 10.0 + 1.0
        If Double.IsNaN(expo) Then expo = SseGlossinessExponentMin
        expo = Math.Min(Math.Max(expo, SseGlossinessExponentMin), SseGlossinessExponentMax)
        Return CSng(Math.Pow(2.0, expo))
    End Function

    Private Shared Function SseGlossinessToSmoothness(glossiness As Single) As Single
        Dim expo = Math.Log(Math.Max(CDbl(glossiness), 2.0), 2.0)
        If Double.IsNaN(expo) Then expo = SseGlossinessExponentMin
        expo = Math.Min(Math.Max(expo, SseGlossinessExponentMin), SseGlossinessExponentMax)
        Return CSng((expo - 1.0) / 10.0)
    End Function

    Private Shared Function NormalizeGameRelativePath(rawPath As String, rootPrefix As String) As String
        If String.IsNullOrWhiteSpace(rawPath) Then Return ""

        Dim normalized As String = rawPath.Correct_Path_Separator.Trim().Trim(""""c)
        Dim rootLower As String = rootPrefix.ToLowerInvariant()
        Dim lowered As String = normalized.ToLowerInvariant()

        ' Caso 1: viene absoluto o con prefijo extra, por ejemplo:
        ' C:\...\Data\materials\foo.bgsm
        ' D:\mods\textures\bar.dds
        Dim idx As Integer = lowered.IndexOf("\" & rootLower, StringComparison.OrdinalIgnoreCase)
        If idx >= 0 Then
            normalized = normalized.Substring(idx + 1)
        Else
            ' Caso 2: ya viene relativo pero con slash inicial: \materials\foo.bgsm
            normalized = normalized.TrimStart("\"c)

            ' Caso 3: viene relativo sin prefijo: foo\bar.bgsm
            If Not normalized.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) Then
                normalized = rootPrefix & normalized
            End If
        End If

        normalized = normalized.TrimStart("\"c)

        If Not normalized.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) Then
            normalized = rootPrefix & normalized.StripPrefix(rootPrefix)
        End If

        Return normalized.ToLowerInvariant()
    End Function

    ''' <summary>Memo de <see cref="NormalizeGameRelativePath"/>: función PURA ⇒ bit-idéntico por construcción.
    ''' Existe porque Render.ApplyMaterial llama a CorrectTexturePath 13 veces por malla por frame y cada una
    ''' aloca ~7 strings. Comparador Ordinal a propósito (garantía trivial "misma clave ⇒ mismo valor").</summary>
    Private Shared ReadOnly TexturePathCache As New ConcurrentDictionary(Of String, String)(StringComparer.Ordinal)
    Private Shared ReadOnly MaterialPathCache As New ConcurrentDictionary(Of String, String)(StringComparer.Ordinal)
    Private Shared ReadOnly MeshPathCache As New ConcurrentDictionary(Of String, String)(StringComparer.Ordinal)

    Public Shared Function CorrectTexturePath(Texture As String) As String
        If String.IsNullOrWhiteSpace(Texture) Then Return NormalizeGameRelativePath(Texture, TexturesPrefix)
        Dim hit As String = Nothing
        If TexturePathCache.TryGetValue(Texture, hit) Then Return hit
        Dim v = NormalizeGameRelativePath(Texture, TexturesPrefix)
        TexturePathCache(Texture) = v
        Return v
    End Function

    Public Shared Function CorrectMaterialPath(Texture As String) As String
        If String.IsNullOrWhiteSpace(Texture) Then Return NormalizeGameRelativePath(Texture, MaterialsPrefix)
        Dim hit As String = Nothing
        If MaterialPathCache.TryGetValue(Texture, hit) Then Return hit
        Dim v = NormalizeGameRelativePath(Texture, MaterialsPrefix)
        MaterialPathCache(Texture) = v
        Return v
    End Function

    Public Shared Function CorrectMeshPath(Mesh As String) As String
        If String.IsNullOrWhiteSpace(Mesh) Then Return NormalizeGameRelativePath(Mesh, MeshesPrefix)
        Dim hit As String = Nothing
        If MeshPathCache.TryGetValue(Mesh, hit) Then Return hit
        Dim v = NormalizeGameRelativePath(Mesh, MeshesPrefix)
        MeshPathCache(Mesh) = v
        Return v
    End Function

    ''' <summary>La MISMA normalización, elegida por su raíz. Existe para que la UI pueda sembrar un
    ''' picker con la MISMA regla con la que el render resuelve el string — que es el punto: si la caja
    ''' y el render no coinciden sobre qué archivo nombra ese texto, el picker abre en la raíz del árbol
    ''' y el render igual encuentra el archivo, o al revés.
    ''' <para>⛔ No hay una cuarta regla acá: esto DESPACHA a las tres que ya existen (con sus cachés).
    ''' Una raíz desconocida PERO NO VACÍA cae en <c>NormalizeGameRelativePath</c> con esa raíz, que es
    ''' la sede única. La raíz VACÍA tiene rama propia y no delega — ver la guarda del cuerpo: delegar
    ''' ahí mangla la ruta, porque el anclaje es <c>"\" &amp; raíz</c> y sin raíz eso corta en la primera
    ''' barra.</para></summary>
    Public Shared Function CorrectGameRelativePath(path As String, rootPrefix As String) As String
        If String.Equals(rootPrefix, TexturesPrefix, StringComparison.OrdinalIgnoreCase) Then Return CorrectTexturePath(path)
        If String.Equals(rootPrefix, MaterialsPrefix, StringComparison.OrdinalIgnoreCase) Then Return CorrectMaterialPath(path)
        If String.Equals(rootPrefix, MeshesPrefix, StringComparison.OrdinalIgnoreCase) Then Return CorrectMeshPath(path)
        ' ⛔⛔ RAÍZ VACÍA: NO SE PUEDE DELEGAR, PORQUE MANGLA LA RUTA. `NormalizeGameRelativePath`
        ' ancla en `"\" & raíz`, y con la raíz vacía eso es `IndexOf("\")` — o sea que corta en la
        ' PRIMERA barra y devuelve `character\x.nif` para `actors\character\x.nif`. No es hipotético:
        ' `ALLMeshesDictionary_Filter` declara `RootPrefix = ""` y Wardrobe Manager lo usa para el
        ' esqueleto. El comentario que había acá declaraba ese caso como seguro; era justo el que
        ' rompía. Sin raíz no hay nada que sacar ni que agregar: se normalizan separadores y caja, que
        ' es lo único que la clave del diccionario necesita.
        If String.IsNullOrWhiteSpace(rootPrefix) Then
            Return If(path, "").Correct_Path_Separator().Trim().Trim(""""c).TrimStart("\"c).ToLowerInvariant()
        End If
        Return NormalizeGameRelativePath(path, rootPrefix)
    End Function


    Shared Sub New()

    End Sub
    Public Shared Function AreEquivalentGrayscaleScale(currentScale As Single, newScale As Single, texturePath As String) As Boolean
        If currentScale = newScale Then Return True

        Dim width = GetGrayscaleTextureWidth(texturePath)
        If width <= 0 Then Return False

        Return ScaleToGrayscaleSlot(currentScale, width) = ScaleToGrayscaleSlot(newScale, width)
    End Function
    Public Shared Function ScaleToGrayscaleSlot(scale As Single, width As Integer) As Integer
        If width <= 0 Then Return 0
        Return Math.Max(0, Math.Min(width, CInt(width * scale)))
    End Function
    Private Shared Function GetGrayscaleTextureWidth(texturePath As String) As Integer
        If String.IsNullOrWhiteSpace(texturePath) Then Return 0

        Dim normalized = CorrectTexturePath(texturePath)
        If String.IsNullOrWhiteSpace(normalized) Then Return 0

        Return GrayscaleTextureWidthCache.GetOrAdd(normalized,
            Function(key)
                Dim bmp As Bitmap = Nothing
                Try
                    bmp = CreateBitmapFromDDS(FilesDictionary_class.GetBytes(key))
                    Return If(bmp IsNot Nothing, bmp.Width, 0)
                Catch
                    Return 0
                Finally
                    If bmp IsNot Nothing Then bmp.Dispose()
                End Try
            End Function)
    End Function
    ''' <summary>One difference found by <see cref="GetDifferences"/>: the public property
    ''' name and the two values that did not compare equal. Either value may be Nothing.</summary>
    Public Class MaterialDifference
        Public Property PropertyName As String
        Public Property ValueA As Object
        Public Property ValueB As Object
        Public Sub New(name As String, a As Object, b As Object)
            PropertyName = name
            ValueA = a
            ValueB = b
        End Sub
    End Class

    ''' <summary>Inspecciona cada propiedad publica de instancia y devuelve las que no comparan iguales, con el
    ''' mismo set de reglas por tipo que <see cref="AreEqualWithTrace"/>: Single por igualdad (con la excepcion
    ''' de <see cref="GrayscaleToPaletteScale"/>), String por OrdinalIgnoreCase, Type por Equals Nothing-safe,
    ''' <see cref="MaterialLib.BaseMaterialFile"/> siempre igual (es el subyacente) y el resto por Object.Equals.
    ''' <para>Con uno de los dos en Nothing devuelve un unico entry "&lt;instance&gt;" reflejando la asimetria;
    ''' con los dos en Nothing, lista vacia.</para>
    ''' <para><c>NifShaderType</c> entra como cualquier otra propiedad y ninguno de los dos caminos lo excluye:
    ''' tipo y flags estan desacoplados (el tipo se lee y escribe fiel del shader, no se deriva de los flags),
    ''' asi que compararlo es legitimo y util para el diagnostico del bake contra el FaceGen del CK.</para>
    ''' <para>Existe para que los call sites que necesitan reportar QUE difiere no dupliquen el bucle de
    ''' reflexion; AreEqualWithTrace delega aca, asi que toda propiedad nueva queda cubierta en los dos.</para></summary>
    ''' <param name="ignoreNames">Propiedades a OMITIR. Nothing = comparar todo (contrato historico). El gating
    ''' del editor pasa <see cref="NifShaderOnlyPropertyNames"/> para excluir el estado solo-NIF.</param>
    Public Shared Function GetDifferences(a As FO4UnifiedMaterial_Class, b As FO4UnifiedMaterial_Class,
                                          Optional ignoreNames As ICollection(Of String) = Nothing) As List(Of MaterialDifference)
        Dim diffs As New List(Of MaterialDifference)

        ' Edge case nulls — replica el contrato de AreEqualWithTrace ("a Is b").
        If a Is Nothing AndAlso b Is Nothing Then Return diffs
        If a Is Nothing OrElse b Is Nothing Then
            diffs.Add(New MaterialDifference("<instance>", a, b))
            Return diffs
        End If

        ' ESTE DIFF SE ARMA POR REFLEXIÓN SOBRE LAS PROPIEDADES **PUBLIC** DE ESTA CLASE.
        ' O sea: `Public` acá NO es decoración de superficie, es lo que hace que un campo se COMPARE.
        ' Demotar una propiedad a `Friend` no rompe la compilación — la saca de esta enumeración y el
        ' diff deja de mirarla, en silencio, devolviendo "no hay diferencias" sobre un campo que cambió.
        ' Es el peor modo de falla posible para un comparador: un gate que no puede ponerse rojo.
        ' ⇒ NO demotar propiedades de FO4UnifiedMaterial_Class sin cambiar ANTES este mecanismo. (Un campo que no vive en el archivo sale
        ' de la comparacion contra el archivo por NifShaderOnlyPropertyNames, no demotandolo: asi NifGlossiness, pre-S7 7-dic.)
        Dim tipo As Type = GetType(FO4UnifiedMaterial_Class)
        Dim props = tipo.GetProperties(BindingFlags.Public Or BindingFlags.Instance) _
                       .Where(Function(p) p.GetIndexParameters().Length = 0).ToList()
        ' ESTA RED NO CUBRE EL CASO CONTRA EL QUE SE ESCRIBIÓ, y conviene decirlo en vez de dar una
        ' sensación falsa: sólo salta si desaparecen TODAS las propiedades públicas, y el escenario real
        ' —demotar UNA a Friend— deja el contador alto, el gate verde y el comparador ciego a ese campo.
        ' Un gate que no puede ponerse rojo por su propio defecto (00-reglas-epistemica §9).
        ' La protección de verdad es la de arriba: NO demotar propiedades de esta clase. Esto es sólo un
        ' cable-trampa para el colapso total (p.ej. si alguien cambia el tipo sobre el que se reflexiona).
        If props.Count = 0 Then
            Throw New InvalidOperationException(
                "FO4UnifiedMaterial_Class exposes no public instance properties: the reflection diff " &
                "cannot compare anything. If someone demoted them to Friend, this comparer went blind.")
        End If

        For Each prop In props
            If ignoreNames IsNot Nothing AndAlso ignoreNames.Contains(prop.Name) Then Continue For
            Dim valA = prop.GetValue(a, Nothing)
            Dim valB = prop.GetValue(b, Nothing)
            Dim equal As Boolean
            Select Case prop.PropertyType
                Case GetType(Single)
                    If prop.Name.Equals(NameOf(GrayscaleToPaletteScale), StringComparison.Ordinal) Then
                        Dim texturePath = If(String.IsNullOrWhiteSpace(a.GreyscaleTexture), b.GreyscaleTexture, a.GreyscaleTexture)
                        equal = AreEquivalentGrayscaleScale(CType(valA, Single), CType(valB, Single), texturePath)
                    Else
                        equal = CType(valA, Single) = CType(valB, Single)
                    End If
                Case GetType(String)
                    equal = String.Equals(TryCast(valA, String), TryCast(valB, String), StringComparison.OrdinalIgnoreCase)
                Case GetType(Type)
                    If valA Is Nothing OrElse valB Is Nothing Then
                        equal = valA Is valB
                    Else
                        equal = valA.Equals(valB)
                    End If
                Case GetType(MaterialLib.BaseMaterialFile)
                    equal = True
                Case Else
                    equal = Object.Equals(valA, valB)
            End Select

            If Not equal Then
                diffs.Add(New MaterialDifference(prop.Name, valA, valB))
            End If
        Next

        Return diffs
    End Function

    ''' <summary>
    ''' Compara dos instancias de FO4UnifiedMaterial_Class inspeccionando
    ''' cada propiedad y trazando su valor y resultado.
    ''' Nothing vs Nothing = True; Nothing vs objeto real = False.
    '''
    ''' Implementado en términos de <see cref="GetDifferences"/>: cualquier propiedad nueva
    ''' se cubre automáticamente, incluyendo <c>NifShaderType</c>, que ahora es un campo
    ''' independiente (tipo y flags desacoplados; el tipo no se deriva de los flags).
    ''' </summary>
    Public Shared Function AreEqualWithTrace(a As FO4UnifiedMaterial_Class, b As FO4UnifiedMaterial_Class) As Boolean
        ' Edge case nulls — preservar contrato histórico exacto.
        If a Is Nothing OrElse b Is Nothing Then
            Return a Is b
        End If
        Return GetDifferences(a, b).Count = 0
    End Function

    ''' <summary>
    ''' Compara dos instancias de FO4UnifiedMaterial_Class usando el comparador generado.
    ''' </summary>
    Public Function AreEqualTo(b As FO4UnifiedMaterial_Class) As Boolean
        If Me Is Nothing OrElse b Is Nothing Then Return Me Is b
        Return AreEqualWithTrace(Me, b)
    End Function

    ''' <summary>Igualdad restringida al estado del ARCHIVO de material: ignora los campos solo-NIF
    ''' de <see cref="NifShaderOnlyPropertyNames"/>. La usa Revisa_Material (WM) para no exigir
    ''' "grabar el material" cuando el único cambio es el shader type (que vive en el NIF).</summary>
    Public Function AreEqualToMaterialFile(b As FO4UnifiedMaterial_Class) As Boolean
        If Me Is Nothing OrElse b Is Nothing Then Return Me Is b
        Return GetDifferences(Me, b, CamposSoloDelNif()).Count = 0
    End Function

    ' --- ShouldSerialize / Reset for Color properties (PropertyGrid bold detection) ---
    Private Shared ReadOnly DefaultWhite As Color = Color.FromArgb(255, 255, 255, 255)
    Private Shared ReadOnly DefaultGray As Color = Color.FromArgb(255, 128, 128, 128)

    Public Function ShouldSerializeSpecularColor() As Boolean
        Return SpecularColor <> DefaultWhite
    End Function
    Public Sub ResetSpecularColor()
        SpecularColor = DefaultWhite
    End Sub

    Public Function ShouldSerializeEmittanceColor() As Boolean
        Return EmittanceColor <> DefaultWhite
    End Function
    Public Sub ResetEmittanceColor()
        EmittanceColor = DefaultWhite
    End Sub

    Public Function ShouldSerializeHairTintColor() As Boolean
        Return HairTintColor <> DefaultGray
    End Function
    Public Sub ResetHairTintColor()
        HairTintColor = DefaultGray
    End Sub

    Public Function ShouldSerializeSkinTintColor() As Boolean
        Return SkinTintColor <> DefaultGray
    End Function
    Public Sub ResetSkinTintColor()
        SkinTintColor = DefaultGray
    End Sub

    Public Function ShouldSerializeBaseColor() As Boolean
        Return BaseColor <> DefaultWhite
    End Function
    Public Sub ResetBaseColor()
        BaseColor = DefaultWhite
    End Sub

End Class

Public Class ShaderTypeConverter
    Inherits ComponentModel.EnumConverter

    Public Sub New()
        MyBase.New(GetType(NiflySharp.Enums.BSLightingShaderType))
    End Sub

    ''' <summary>The list is the material's (FO4UnifiedMaterial_Class.TiposDelSelector): with a Fallout 4 material file applied the
    ''' types the factory's cascade can give; otherwise the types the block's game builds (plus the current one if the NIF carries a
    ''' type its game does not build). Without a material at hand, every Shader Type.</summary>
    Public Overrides Function GetStandardValues(context As ITypeDescriptorContext) As StandardValuesCollection
        Dim m = TryCast(context?.Instance, FO4UnifiedMaterial_Class)
        If m IsNot Nothing AndAlso m.IsBGSM() Then Return New StandardValuesCollection(m.TiposDelSelector())
        Return MyBase.GetStandardValues(context)
    End Function
End Class

Public Class DictionaryFilePickerEditor
    Inherits UITypeEditor
    Public Overrides Function GetEditStyle(context As ITypeDescriptorContext) As UITypeEditorEditStyle
        Return UITypeEditorEditStyle.Modal
    End Function
    Public Overrides Function EditValue(context As ITypeDescriptorContext, provider As IServiceProvider, value As Object) As Object
        Dim dictProvider = FilesDictionary_class.TexturesDictionary_Filter.DictionaryProvider
        If dictProvider Is Nothing Then
            MessageBox.Show("Set DictionaryFilePickerConfig.DictionaryProvider before using.", "Dictionary Selector", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return value
        End If

        Dim filtered = FilesDictionary_class.GetFilteredKeys(FilesDictionary_class.TexturesDictionary_Filter)
        Dim initialKey As String = FO4UnifiedMaterial_Class.CorrectTexturePath(TryCast(value, String))

        Using frm As New DictionaryFilePicker_Form(filtered, FilesDictionary_class.TexturesDictionary_Filter.RootPrefix, FilesDictionary_class.TexturesDictionary_Filter.AllowedExtensions, initialKey)
            If frm.ShowDialog() = DialogResult.OK Then
                Dim sel = frm.DictionaryPicker_Control1.SelectedKey
                If Not String.IsNullOrEmpty(sel) Then Return IO.Path.GetRelativePath(TexturesPrefix, sel)
            End If
        End Using

        Return value
    End Function


End Class

Public Class InhertedBGEMShader
    Inherits BSEffectShaderProperty
End Class
Public Class InhertedBGSMshader
    Inherits BSLightingShaderProperty
End Class


