Option Strict On
Option Explicit On

Imports System.Numerics
Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>pre-S7 paso 11 (F1-H4, unidad 2; propuesta_pre_s7.md §2.10.5; respuesta_plan_q4_q5_q15.md § rv-113; decisiones del usuario del
''' 3-dic: A2 de peso, B3 + B'1, A'1, A''): QUE FORMA DEL ACTOR RECIBE QUE del pase de peso de Fallout 4, una sola sede. Transcribe los tres
''' pasos del exe que deciden las entradas del constructor del arreglo <c>0x140652550</c> (<see cref="BoneScaleArray"/>):
''' <list type="number">
''' <item>EL DECLARANTE, <c>0x140651E20</c> (<c>0x140651EA0..FA0</c>): el inventario del actor en su orden (el CNTO y despues el outfit, cada
''' objeto nuevo al final: <c>0x14034F290</c>, <c>0x140504D80</c>), solo lo puesto (<c>0x14034A9F0</c>), solo ARMO (<c>[form+0x1A] = 0x1D</c>);
''' de cada uno sus ARMA en el orden del registro (<c>[armo+0x2A8]</c>, zancada 0x10) y el PRIMER ARMA con mapa de sculpt para el sexo crudo
''' del actor (<c>[arma + sexo*8 + 0x218] &lt;&gt; 0</c>, <c>0x140651F45..F74</c>; el sexo de <c>0x1406448B0</c>, <c>0x140651F57</c>) corta
''' las dos vueltas.</item>
''' <item>LA LISTA, <c>0x140661730</c>: las 44 entradas del biped (zancada 0x58); una entrada sin ARMA se saltea; la primera entrada cuyo ARMA
''' es el declarante da «el 3D del declarante» (<c>0x140661773..790</c>: comparado contra el ARMA de la ENTRADA, el que se cargo); las
''' demas van a la lista salvo las de ARMA con el bit 0x40 de sus banderas de record, «No Underarmor Scaling» (<c>0x140661795..79D</c>;
''' indice 6 de las banderas de ARMA en <c>WbSchemaGen_FO4.vb:363</c>). Sin declarante, toda entrada con ARMA va a la lista
''' (<c>0x140661773..776</c>).</item>
''' <item>POR GEOMETRIA, <c>0x140665140</c>: una geometria sin skin (<c>[geo+0x140]</c> nulo) no recibe nada (<c>0x14066514B..15B</c>).
''' Con skin: el mapa de peso siempre; la NNAM si la geometria o su padre directo (<c>[geo+0x28]</c>) es el 3D del declarante o un 3D de la
''' lista (<c>0x140665173..186</c>, <c>0x1406651E9..2CC</c>, <c>0x1406652B7..2C4</c>); el mapa de sculpt DEL DECLARANTE solo si es (o su
''' padre directo es) un 3D de la lista (<c>0x1406652D8..2E0</c>).</item>
''' </list>
''' <para>La NNAM de esta regla es la de la geometria; si el actor la tiene la decide la ley del pase (<see cref="BoneScaleArray.NnamDelActor"/>:
''' la bandera <c>[rsp+0x20]</c> de <c>0x140651E20</c> se prende con una NNAM distinta de (0, 0, 0) y la apaga un posZ &lt;= 0;
''' <c>re\paso11\nnam_ley.md</c>). Por eso <see cref="Resolver"/> no recibe la raza: la «presencia del subregistro» que decia la firma de
''' rv-113 no es lo que lee el exe (una NNAM (0, 0, 0) no pasa, <c>0x14065207A..099</c>).</para>
''' <para>La cabeza y todo lo que no es una entrada del biped (las head parts, <c>Pieza = -1</c>): peso si, NNAM y sculpt nunca (no es
''' una entrada de la lista; el otro llamador del constructor para la cara, <c>0x140661870</c>, pasa NNAM y sculpt nulos, <c>0x140661972</c>,
''' <c>0x14066197C</c>).</para>
''' <para>El 3D de una entrada es la raiz del NIF cargado de su ARMA (el <c>partClone</c> del biped); el padre directo de una forma se toma
''' con <see cref="NifLinkLaw"/> (el ultimo NiNode que la enlaza), nunca con el primero del archivo.</para>
''' Gate: ParityGate <c>bone-scale-array</c> [bsa-receptores]; mutante (Debug) <c>bsa-nnam-head</c>: la NNAM tambien a la cabeza.</summary>
Public NotInheritable Class BipedScaleTargets

    Private Sub New()
    End Sub

    ''' <summary>Una pieza puesta, en el orden del inventario del motor (el CNTO y despues el outfit, cada objeto nuevo al final:
    ''' <c>0x14034F290</c>, <c>0x140504D80</c>); solo lo puesto (<c>0x14034A9F0</c>).</summary>
    Public NotInheritable Class PiezaPuesta
        Public Sub New(armo As Canon.ArmoFO4, addons As IReadOnlyList(Of Canon.ArmaFO4), arma3D As Canon.ArmaFO4, ocupaElBiped As Boolean)
            Me.Armo = armo
            Me.Addons = If(addons, Array.Empty(Of Canon.ArmaFO4)())
            Me.Arma3D = arma3D
            Me.OcupaElBiped = ocupaElBiped
        End Sub
        Public ReadOnly Property Armo As Canon.ArmoFO4
        ''' <summary>Los ARMA del ARMO, en el orden del registro (lo que recorre el declarante).</summary>
        Public ReadOnly Property Addons As IReadOnlyList(Of Canon.ArmaFO4)
        ''' <summary>El ARMA cuyo 3D se cargo (ArmoAddonLaw, P-ADDON): el ARMA de la entrada del biped. Nothing = sin 3D.</summary>
        Public ReadOnly Property Arma3D As Canon.ArmaFO4
        ''' <summary>La pieza ocupa al menos una de las 44 entradas del biped (la regla de la ranura <c>0x1403597E0</c>, P-RANURA).</summary>
        Public ReadOnly Property OcupaElBiped As Boolean
    End Class

    ''' <summary>Una geometria del actor: el NIF del que salio, la forma, y su pieza (indice en las piezas; -1 = la cabeza y todo lo que no es
    ''' una entrada del biped).</summary>
    Public Structure Geometria
        Public Pieza As Integer
        Public Nif As NifFile
        Public Forma As INiShape
    End Structure

    ''' <summary>Lo que recibe una forma: el mapa de peso si / no, la NNAM si / no (la de la geometria), y el ARMA cuyo mapa de sculpt del sexo
    ''' recibe (el declarante) o Nothing.</summary>
    Public Structure Receptor
        Public Peso As Boolean
        Public Nnam As Boolean
        Public Sculpt As Canon.ArmaFO4
    End Structure

    ''' <summary>El declarante del sculpt (<c>0x140651E20</c>, <c>0x140651F00..FA0</c>): el primer ARMA, recorriendo las piezas en su orden y
    ''' los ARMA de cada una en el orden del registro, con mapa de sculpt para el sexo crudo. Nothing si ninguno.</summary>
    Public Shared Function Declarante(piezas As IReadOnlyList(Of PiezaPuesta), esMujer As Boolean) As Canon.ArmaFO4
        If piezas Is Nothing Then Return Nothing
        For Each p In piezas
            If p Is Nothing Then Continue For
            For Each a In p.Addons
                If a IsNot Nothing AndAlso SculptDelSexo(a, esMujer) IsNot Nothing Then Return a
            Next
        Next
        Return Nothing
    End Function

    ''' <summary>El mapa de sculpt de un ARMA para un sexo, como lo arma la carga del ARMA (<c>TESObjectARMA::Load</c> <c>0x14045E6E0</c>):
    ''' BSMP fija el sexo (4 bytes, <c>0x14045ED0C..1A</c>), BSMB el nombre del hueso (<c>0x14045EA08..25</c>, un BSFixedString del pool sin
    ''' mayusculas) y cada BSMS (12 bytes, <c>0x14045EDC5..D3</c>) se inserta en el mapa de ese sexo <c>[arma + sexo*8 + 0x218]</c>, creado con
    ''' el primer BSMS (<c>0x14045EDDC..E15</c>); dos bloques del mismo sexo van al MISMO mapa y un hueso repetido se pisa con el ultimo
    ''' (<c>0x14045FDE0</c>: clave ya presente, <c>0x14045FF6C..80</c>). Nothing si el ARMA no tiene ningun BSMS de ese sexo (el puntero nulo).
    ''' El comparador es el del pool (<see cref="StringComparer.OrdinalIgnoreCase"/>, el que exige <see cref="BoneScaleArray.Construir"/>).</summary>
    Public Shared Function SculptDelSexo(arma As Canon.ArmaFO4, esMujer As Boolean) As Dictionary(Of String, Vector3)
        If arma Is Nothing Then Return Nothing
        Dim sexo As UInteger = If(esMujer, 1UI, 0UI)
        Dim m As Dictionary(Of String, Vector3) = Nothing
        For Each blq In arma.SculptData
            If blq.BoneScaleModifierSetTargetGender <> sexo Then Continue For
            For Each b In blq.BoneScaleModifiers
                If m Is Nothing Then m = New Dictionary(Of String, Vector3)(StringComparer.OrdinalIgnoreCase)
                m(If(b.BoneScaleModifierBoneName, "")) = New Vector3(b.BoneScaleDeltaX, b.BoneScaleDeltaY, b.BoneScaleDeltaZ)
            Next
        Next
        Return m
    End Function

    ''' <summary>Lo que recibe cada geometria (en el orden de <paramref name="geometrias"/>).</summary>
    ''' <param name="esMujer">El sexo CRUDO: el declarante llama a <c>0x1406448B0</c> (<c>0x140651F57</c>, <c>[npc+0x70] And 1</c>, sin el
    ''' bit 19 ni «Ungendered») y lee el mapa de ese sexo en <c>[arma + sexo*8 + 0x218]</c> (<c>0x140651F5C..5F</c>). En la app,
    ''' <c>state.IsFemale</c> de la NPC de rasgos; nunca el sexo de animacion (tabla de sexos de rv-72).</param>
    Public Shared Function Resolver(piezas As IReadOnlyList(Of PiezaPuesta), geometrias As IReadOnlyList(Of Geometria),
                                    esMujer As Boolean) As Receptor()
        If geometrias Is Nothing Then Return Array.Empty(Of Receptor)()
        Dim decl = Declarante(piezas, esMujer)

        ' La lista (0x140661730). Por indice de pieza: 1 = el 3D del declarante, 2 = un 3D de la lista, 0 = ninguno.
        Dim papel(If(piezas Is Nothing, 0, piezas.Count)) As Integer   ' una de mas: sin piezas queda un arreglo de 1 que nadie indexa
        Dim hayDeclarante3D = False
        If piezas IsNot Nothing Then
            For i = 0 To piezas.Count - 1
                Dim p = piezas(i)
                If p Is Nothing OrElse Not p.OcupaElBiped OrElse p.Arma3D Is Nothing Then Continue For   ' entrada sin ARMA: 0x140661760..767
                If decl IsNot Nothing AndAlso p.Arma3D.FormID = decl.FormID Then
                    ' la primera entrada del declarante da su 3D; las siguientes del mismo ARMA no van a la lista (0x14066177D..790)
                    If Not hayDeclarante3D Then papel(i) = 1 : hayDeclarante3D = True
                    Continue For
                End If
                If p.Arma3D.NoUnderarmorScaling Then Continue For                                       ' 0x140661795..79D
                papel(i) = 2
            Next
        End If

        Dim r(geometrias.Count - 1) As Receptor
        For g = 0 To geometrias.Count - 1
            Dim geo = geometrias(g)
            If geo.Nif Is Nothing OrElse geo.Forma Is Nothing Then Continue For
            If Not EngineSkinLaw.HasSkin(geo.Nif, geo.Forma) Then Continue For   ' 0x14066514B..15B; EngineSkinLaw.HasSkin, the one test of the engine's skin (skin sin huesos rev-skin-01)
            Dim rec As New Receptor With {.Peso = True}
            Dim pz = geo.Pieza
            If pz >= 0 AndAlso piezas IsNot Nothing AndAlso pz < piezas.Count AndAlso papel(pz) <> 0 AndAlso EsElTresDeOSuHijo(geo.Nif, geo.Forma) Then
                rec.Nnam = True                                                                             ' 0x1406652B7..2C4
                If papel(pz) = 2 Then rec.Sculpt = decl                                                     ' 0x1406652D8..2E0
            End If
#If DEBUG Then
            ' ParityGate bone-scale-array [bsa-receptores]'s mutant: the NNAM also to the head (the app's rule before pre-S7 with headInst).
            If pz < 0 AndAlso Fo4GBufferConstants.GateMutantOn("bsa-nnam-head") Then rec.Nnam = True
#End If
            r(g) = rec
        Next
        Return r
    End Function

    ''' <summary>La forma es el 3D de su pieza (la raiz de su NIF) o cuelga directo de el (<c>[geo+0x28]</c>, el padre por
    ''' <see cref="NifLinkLaw"/>).</summary>
    Private Shared Function EsElTresDeOSuHijo(nif As NifFile, forma As INiShape) As Boolean
        Dim raiz = nif.GetRootNode()
        If raiz Is Nothing Then Return False
        If ReferenceEquals(forma, raiz) Then Return True
        Return ReferenceEquals(NifLinkLaw.EngineParentNode(nif, NifLinkLaw.Arbol(nif), forma), raiz)
    End Function

End Class
