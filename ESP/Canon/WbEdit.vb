Namespace Canon

    ''' <summary>Edición del árbol parseado.
    '''
    ''' <para>El árbol es a la vez el modelo de lectura, el de edición y el de escritura: se lee de
    ''' él, se modifica en el lugar y se emite. Eso evita tener el mismo layout transcrito en
    ''' varias clases paralelas que después hay que mantener en sincronía a mano.</para>
    '''
    ''' <list type="bullet">
    ''' <item><b>editar</b> = escribir un valor por RUTA (<c>DESC\Description</c>, <c>DATA\Weight</c>)</item>
    ''' <item><b>borrar</b> = sacar el nodo, con lo cual el subrecord DESAPARECE de la salida. Sin
    ''' esto hace falta una bandera paralela por cada campo opcional para distinguir "vacío" de
    ''' "ausente".</item>
    ''' <item><b>agregar</b> = crear el nodo del miembro declarado en la POSICIÓN que le asigna el
    ''' esquema (<see cref="EnsureSubrecord"/>), no al final. El orden no lo elige el llamador.</item>
    ''' </list>
    '''
    ''' <para>Lo que NO vive acá: la metadata de autoría (si es override, si está sucio, FormID
    ''' provisional, prefijo de EditorID, dependencias al guardar). Eso no es layout.</para>
    ''' </summary>
    Public Module WbEdit

        ''' <summary>Separador de tramos de una ruta de campo.</summary>
        Private Const SEPARADOR As Char = "\"c

        ''' <summary>Valor de una hoja por ruta, o Nothing si el nodo no existe.
        ''' Nothing significa AUSENTE; una cadena vacía significa presente y vacía. Son cosas
        ''' distintas y el árbol las distingue sin necesidad de banderas paralelas.</summary>
        Public Function GetValue(root As WbNode, path As String) As Object
            Dim n = root.ByPath(path)
            If n Is Nothing Then Return Nothing
            If n.Children.Count = 1 AndAlso n.Children(0).Children.Count = 0 Then Return n.Children(0).Value
            Return n.Value
        End Function

        ''' <summary>Escribe una hoja por ruta. Devuelve False si el nodo no existe: no lo crea al
        ''' voleo, porque crear un subrecord tiene que respetar la POSICIÓN que le asigna el
        ''' esquema (ver <see cref="EnsureSubrecord"/>).</summary>
        Public Function SetValue(root As WbNode, path As String, value As Object) As Boolean
            Dim n = root.ByPath(path)
            If n Is Nothing Then Return False
            If n.Children.Count = 1 AndAlso n.Children(0).Children.Count = 0 Then n = n.Children(0)
            If n.Children.Count > 0 Then Return False
            n.Value = value
            Return True
        End Function

        ''' <summary>Se asegura de que exista el subrecord donde vive la CUENTA de un arreglo.
        ''' <para>Hay arreglos cuyo tamaño no va con ellos sino en un subrecord aparte. Al emitir, el
        ''' arreglo actualiza ese valor — pero si el subrecord no existe no hay dónde escribirlo, y el
        ''' record sale con la lista y sin su cuenta: al releerlo el lector cuenta cero y la lista
        ''' entera desaparece. Pasa siempre que una lista va de vacía a tener algo.</para>
        ''' <para>Se prueba en el nodo y en sus ancestros, igual que hace la resolución de esa ruta al
        ''' emitir: la cuenta puede vivir a cualquier altura por encima del arreglo.</para></summary>
        Private Sub AsegurarContador(arreglo As WbNode, ctx As WbContext, rutaDeCuenta As String)
            If String.IsNullOrEmpty(rutaDeCuenta) Then Return
            If WbPath.ResolveUpwards(arreglo, rutaDeCuenta) IsNot Nothing Then Return

            Dim limpia = rutaDeCuenta
            While limpia.StartsWith("..\", StringComparison.Ordinal)
                limpia = limpia.Substring(3)
            End While

            Dim n = arreglo.Parent
            While n IsNot Nothing
                If EnsureFieldPath(n, ctx, limpia) IsNot Nothing Then Return
                n = n.Parent
            End While
        End Sub

        ''' <summary>Pone el valor en un nodo ya resuelto.
        ''' <para>Existe para que quien ya encontró el nodo no tenga que volver a buscarlo por ruta: la
        ''' segunda búsqueda puede usar otras reglas y no llegar al mismo lado, que es justo lo que
        ''' hace que un campo se pueda leer y no escribir.</para>
        ''' <para>Si el nodo es el envoltorio de un subrecord con una sola hoja adentro, el valor va en
        ''' la hoja. Un nodo con estructura debajo no es una hoja y no se toca.</para></summary>
        Public Function PonerValor(n As WbNode, valor As Object) As Boolean
            Dim hoja = HojaEditable(n)
            If hoja Is Nothing Then Return False
            hoja.Value = valor
            QuitarBytesSinDescribir(hoja)
            Return True
        End Function

        ''' <summary>Saca del subrecord de esta hoja los nodos de <c>Bytes sin describir</c>, si la hoja
        ''' es de TEXTO.
        '''
        ''' <para>Esos bytes existen para no perder lo que la declaración no supo explicar en la FUENTE.
        ''' Cuando el texto que los dejó se reescribe, ya no describen nada y se le pegan de cola al
        ''' valor nuevo: un <c>FULL</c> roto de 4 bytes se relee como 1 char + 2 sobrantes, y corregir el
        ''' nombre daba <c>oso[NUL]</c> + <c>[NUL][NUL]</c>.</para>
        '''
        ''' <para>⛔ Sólo para hojas de texto, y a propósito. Un sobrante lo deja un campo de LARGO
        ''' VARIABLE que no llenó el subrecord —o sea, un texto—, así que ligarlo a la edición de un
        ''' entero o de una referencia sería tirar bytes de un campo que el usuario no tocó. Vale para
        ''' los TRES textos y no sólo para el traducible: el <c>EDID</c> de un subrecord mal teselado
        ''' tenía exactamente el mismo problema.</para></summary>
        Private Sub QuitarBytesSinDescribir(hoja As WbNode)
            If Not (TypeOf hoja.Def Is WbStringDef OrElse TypeOf hoja.Def Is WbLStringDef OrElse
                    TypeOf hoja.Def Is WbLenStringDef) Then Return
            Dim sr = hoja
            While sr IsNot Nothing AndAlso String.IsNullOrEmpty(sr.Signature)
                sr = sr.Parent
            End While
            If sr Is Nothing Then Return
            For i = sr.Children.Count - 1 To 0 Step -1
                If String.Equals(sr.Children(i).Name, WbSubrecordDef.BytesSinDescribir, StringComparison.Ordinal) Then
                    sr.QuitarHijoEn(i)
                End If
            Next
        End Sub

        ''' <summary>La hoja que <see cref="PonerValor"/> escribiría, o Nothing si ese nodo no es
        ''' escribible. Existe para que quien necesite tocar algo MÁS del nodo escrito —su estado de
        ''' localización, por ejemplo— apunte exactamente a la misma hoja: si el descenso estuviera
        ''' escrito dos veces, un día una copia bajaría y la otra no.</summary>
        Public Function HojaEditable(n As WbNode) As WbNode
            If n Is Nothing Then Return Nothing
            If n.Children.Count = 1 AndAlso n.Children(0).Children.Count = 0 Then n = n.Children(0)
            If n.Children.Count > 0 Then Return Nothing
            Return n
        End Function

        ''' <summary>Busca un subrecord por firma en TODO el árbol, no sólo entre los hijos
        ''' directos.
        ''' <para>Hace falta porque muchos subrecords viven DENTRO de una agrupación: <c>KSIZ</c> y
        ''' <c>KWDA</c> cuelgan del grupo 'Keywords', no del record. Quien pregunta por "el KWDA"
        ''' no tiene por qué saber en qué agrupación quedó.</para></summary>
        Public Function FindSubrecord(root As WbNode, sig As String) As WbNode
            For Each n In root.Walk()
                If String.Equals(n.Signature, sig, StringComparison.Ordinal) Then Return n
            Next
            Return Nothing
        End Function

        ''' <summary>Localiza una hoja por (firma de subrecord, nombre de campo) sin depender de
        ''' cómo se llame la estructura intermedia.
        ''' <para>Hace falta porque los contenedores no se llaman igual en los dos juegos: el
        ''' <c>DATA</c> del ARMO es una estructura sin nombre en Fallout 4 y una llamada 'Data' en
        ''' Skyrim. Quien pregunte por "el Value del DATA" tiene que poder escribir lo mismo para
        ''' los dos, o vuelven a hacer falta dos códigos.</para></summary>
        Public Function FindField(root As WbNode, sig As String, fieldName As String) As WbNode
            Dim srNode = FindSubrecord(root, sig)
            If srNode Is Nothing Then Return Nothing
            For Each n In srNode.Walk()
                If n Is srNode Then Continue For
                If n.Children.Count = 0 AndAlso String.Equals(n.Name, fieldName, StringComparison.Ordinal) Then Return n
            Next
            Return Nothing
        End Function

        ''' <summary>Valor de un campo por (firma, nombre). Nothing = ausente.</summary>
        Public Function GetField(root As WbNode, sig As String, fieldName As String) As Object
            Dim n = FindField(root, sig, fieldName)
            Return n?.Value
        End Function

        ''' <summary>Escribe un campo por (firma, nombre). False si no existe.</summary>
        Public Function SetField(root As WbNode, sig As String, fieldName As String, value As Object) As Boolean
            Dim n = FindField(root, sig, fieldName)
            If n Is Nothing Then Return False
            n.Value = value
            Return True
        End Function

        ''' <summary>Saca un hijo directo de la raíz por firma de subrecord. Devuelve cuántos sacó.
        ''' Es la operación de "sacale la descripción".</summary>
        Public Function RemoveSubrecord(root As WbNode, sig As String) As Integer
            Dim removed = 0
            For i = root.Children.Count - 1 To 0 Step -1
                If String.Equals(root.Children(i).Signature, sig, StringComparison.Ordinal) Then
                    root.QuitarHijoEn(i)
                    removed += 1
                End If
            Next
            Return removed
        End Function

        ''' <summary>Saca TODOS los subrecords de esa firma, cuelguen de donde cuelguen. Devuelve
        ''' cuantos saco.
        ''' <para>⛔ NO es una disciplina de busqueda nueva: usa <see cref="FindSubrecord"/>, que ya
        ''' recorre el arbol entero, aplicada en bucle. Por eso hereda su semantica — y su riesgo: una
        ''' firma que aparece en dos lugares distintos del mismo record (el <c>FULL</c> de la raiz y el
        ''' de cada <c>Combination</c>) se saca en LOS DOS. Solo vale para firmas que aparecen una vez
        ''' por rama, y quien la llama se hace cargo de eso.</para></summary>
        Public Function RemoveSubrecordEnTodoElArbol(root As WbNode, sig As String) As Integer
            If root Is Nothing OrElse String.IsNullOrEmpty(sig) Then Return 0
            Dim sacados = 0
            While True
                Dim n = FindSubrecord(root, sig)
                If n Is Nothing OrElse n.Parent Is Nothing Then Exit While
                Dim i = n.Parent.IndiceDeHijo(n)
                If i < 0 Then Exit While
                n.Parent.QuitarHijoEn(i)
                sacados += 1
            End While
            Return sacados
        End Function

        ''' <summary>El nodo del contenedor declarado, CREANDOLO en su posicion si no esta. Es
        ''' <see cref="EnsureSubrecord"/> pero indexado por nombre de definicion en vez de por firma.
        ''' <para>La posicion sale de la DECLARACION, no del orden en que se llame: un grupo fuera de
        ''' orden hace que la relectura descarte todo lo que venga despues.</para></summary>
        Public Function EnsureGroup(root As WbNode, def As WbRecordDef, groupName As String, ctx As WbContext) As WbNode
            For Each c In root.Children
                Dim dc = TryCast(c.Def, WbMemberDef)
                If dc IsNot Nothing AndAlso String.Equals(dc.Name, groupName, StringComparison.Ordinal) Then Return c
            Next
            Dim memberIdx = -1
            For i = 0 To def.Members.Length - 1
                If String.Equals(def.Members(i).Name, groupName, StringComparison.Ordinal) Then
                    memberIdx = i
                    Exit For
                End If
            Next
            If memberIdx < 0 Then Return Nothing
            Return InsertarEnPosicionDeclarada(root, def, def.Members(memberIdx).CreateRequired(ctx))
        End Function

        ''' <summary>Saca el CONTENEDOR declarado que agrupa a varios subrecords, por su nombre de
        ''' definicion. Devuelve cuantos saco.
        '''
        ''' <para>Existe porque <see cref="RemoveSubrecord"/> mira SOLO los hijos directos de la raiz,
        ''' y un monton de subrecords no cuelgan de ahi: <c>KSIZ</c> y <c>KWDA</c> son hijos del grupo
        ''' <c>Keywords</c>, asi que pedirlos por firma devolvia 0 y el codigo que crei que los sacaba
        ''' no sacaba nada.</para>
        '''
        ''' <para>⛔ La llave es el <b>nombre de la definicion</b>, no la firma, y eso NO es un detalle:
        ''' es la misma decision que <c>CanonHerencia</c> ya tomo y documento. Buscar por firma en todo
        ''' el arbol seria una tercera disciplina de busqueda al lado de <see cref="FindSubrecord"/> y
        ''' <c>ByFieldPath</c>, y ademas ambigua — <c>FULL</c> esta en la raiz del <c>NPC_</c> y otra vez
        ''' adentro de cada <c>Combination</c> del Object Template.</para>
        '''
        ''' <para>Sacar el grupo se lleva a sus miembros: es la operacion de "este record NO declara
        ''' keywords", distinta de escribir un contador en cero, que SI las declara y las deja vacias.</para></summary>
        Public Function RemoveGroup(root As WbNode, groupName As String) As Integer
            If root Is Nothing OrElse String.IsNullOrEmpty(groupName) Then Return 0
            Dim removed = 0
            For i = root.Children.Count - 1 To 0 Step -1
                Dim d = TryCast(root.Children(i).Def, WbMemberDef)
                If d IsNot Nothing AndAlso String.Equals(d.Name, groupName, StringComparison.Ordinal) Then
                    root.QuitarHijoEn(i)
                    removed += 1
                End If
            Next
            Return removed
        End Function

        ''' <summary>Devuelve el nodo de una ruta de campo, CREANDO los niveles que falten.
        '''
        ''' <para>Existe porque sin esto nada recién creado acepta campos: un record nuevo, o un elemento
        ''' recién agregado a una lista, nacen sólo con lo que el formato marca como obligatorio, y
        ''' escribirles cualquier otro campo no hace nada y no avisa.</para>
        '''
        ''' <para>Busca con BACKTRACKING, igual que la lectura: un tramo puede significar más de una cosa
        ''' —bajar por un hijo, nombrar al nodo en el que ya estamos, o pedir otra rama de una
        ''' alternativa— y hay que quedarse con la interpretación bajo la cual el RESTO de la ruta
        ''' llega a destino. Elegir la primera que parece encajar falla en los casos reales: un elemento
        ''' de lista puede tener un hijo que se llama igual que él.</para>
        '''
        ''' <para>No crea nada si la ruta ya resuelve, así que mirar un record no le agrega nada. Y lo que
        ''' se crea probando un camino que después no llega se deshace, para no dejar basura.</para></summary>
        Public Function EnsureFieldPath(nodo As WbNode, ctx As WbContext, ruta As String) As WbNode
            If nodo Is Nothing OrElse String.IsNullOrEmpty(ruta) Then Return Nothing
            Dim ya = nodo.ByFieldPath(ruta)
            If ya IsNot Nothing Then Return ya
            Dim pasos = PasosDe(ruta)
            Return Asegurar(nodo, ctx, pasos, 0, ramasVigentes:=False)
        End Function

        ''' <summary>Los tramos de una ruta, sin los vacíos.</summary>
        Private Function PasosDe(ruta As String) As String()
            Return ruta.Split(SEPARADOR).Where(Function(x) x.Trim().Length > 0).ToArray()
        End Function

        ''' <summary>La ÚNICA resolución de una ruta de escritura: la usan <see cref="EnsureFieldPath"/> y
        ''' <see cref="AsegurarRutaConRamasVigentes"/>.
        ''' <para><paramref name="ramasVigentes"/>: en cada nodo al que la búsqueda LLEGA (no en la raíz, que la
        ''' asegura quien llama) se deja puesta la rama que el decisor elige AHORA
        ''' (<see cref="AsegurarRamaVigente"/>) antes de seguir con el tramo que viene. Es lo que
        ''' <see cref="AsegurarRutaConRamasVigentes"/> hacía tramo por tramo; ahora lo hace sobre la ruta ENTERA,
        ''' con el mismo backtracking que <see cref="EnsureFieldPath"/>: resolver cada tramo SUELTO elegía el primer
        ''' miembro que el tramo nombraba sin mirar el resto de la ruta, y en un nivel con firmas repetidas
        ''' («NNAM\Female Neck Fat Adjustments Scale\X») aterrizaba en el miembro equivocado.</para></summary>
        Private Function Asegurar(cur As WbNode, ctx As WbContext, pasos As String(), idx As Integer,
                                  ramasVigentes As Boolean) As WbNode
            If cur Is Nothing Then Return Nothing
            If ramasVigentes AndAlso idx > 0 Then
                cur = AsegurarRamaVigente(cur, ctx)
                If cur Is Nothing Then Return Nothing
            End If
            If idx >= pasos.Length Then Return cur
            Dim tramo = pasos(idx).Trim()

            ' 1) Bajar por un hijo que ya está.
            Dim hijo = cur.ByFieldPath(tramo)
            If hijo IsNot Nothing Then
                Dim r = Asegurar(hijo, ctx, pasos, idx + 1, ramasVigentes)
                If r IsNot Nothing Then Return r
            End If

            ' 2) El tramo nombra al nodo en el que ya estamos. Pasa cuando la ruta de un campo de una
            '    lista arranca nombrando al elemento, y también cuando un subrecord y la estructura que
            '    lleva adentro se llaman igual.
            If NombraA(cur, tramo) Then
                Dim r = Asegurar(cur, ctx, pasos, idx + 1, ramasVigentes)
                If r IsNot Nothing Then Return r
            End If

            ' 3) Otra rama de una alternativa.
            Dim rama = ReevaluarAlternativa(cur, ctx, tramo)
            If rama IsNot Nothing Then
                Dim r = Asegurar(rama, ctx, pasos, idx + 1, ramasVigentes)
                If r IsNot Nothing Then Return r
            End If

            ' 4) Cada MIEMBRO declarado que el tramo nombra, por su identidad: bajar por el hijo que ya es de
            '    ese miembro o crearlo. Si el resto de la ruta igual no llega, lo creado se deshace.
            Return AsegurarPorMiembro(cur, ctx, pasos, idx, tramo, hijo, ramasVigentes)
        End Function

        ''' <summary>El paso 4 de <see cref="Asegurar"/>: prueba, EN EL ORDEN DE LA DECLARACIÓN, cada miembro de
        ''' este nivel que el tramo nombra, y se queda con el primero bajo el cual el RESTO de la ruta llega.
        '''
        ''' <para>⛔ POR QUÉ POR MIEMBRO Y NO POR FIRMA. Un nivel puede declarar varios miembros con la MISMA firma:
        ''' la NNAM del hombre y la de la mujer de una RACE de Fallout 4 (<c>wbDefinitionsFO4.pas:11269</c> y
        ''' <c>:11287</c>), las dos ANAM del esqueleto, las dos WMAP, las tres NNAM de las capas de WATR en Skyrim… El
        ''' tramo de firma («NNAM») no elige entre ellas: elige el RESTO de la ruta («Female Neck Fat Adjustments
        ''' Scale»). Resolverlo por firma tomaba siempre el PRIMER miembro (el del hombre); el resto no llegaba, la
        ''' escritura devolvía <c>False</c> en silencio y la NNAM de la mujer no se podía crear.</para>
        '''
        ''' <para>⛔ Y ROMPÍA LO QUE YA ESTABA. Después de insertar, el nodo «nuevo» se buscaba otra vez por firma
        ''' (<c>cur.ByFieldPath(tramo)</c>), que devuelve el PRIMER hijo con esa firma: el del hombre que ya estaba.
        ''' Al deshacer se sacaba ESE —medido el 14-dic sobre la biblioteca del paso 11: escribir la X de la NNAM de
        ''' la mujer en una raza nueva dejaba la X de la NNAM del hombre en 0 (0,3 antes)— y en un subrecord de una
        ''' sola hoja (la ANAM) quedaba un segundo nodo vacío del miembro del hombre. Acá el nodo que se baja y el
        ''' que se deshace es EL QUE SE INSERTÓ.</para>
        '''
        ''' <para>Es la regla de xEdit: el miembro es un ÍNDICE de la definición, no una firma.
        ''' <c>TwbMainRecord.Add</c> (<c>wbImplementation.pas:9153-9163</c>) busca el miembro por nombre o firma,
        ''' toma el elemento de ese índice (<c>GetElementBySortOrder(i + …)</c>) y, si no está, lo crea en ese índice
        ''' (<c>Assign(i, nil, False)</c>); la posición en el record la da el orden de los índices
        ''' (<c>wbMergeSortPtr(…, CompareSubRecords)</c>, <c>CompareSubRecords</c> = <c>SortOrder</c>,
        ''' <c>:2122-2135</c>). Acá la posición la da <see cref="PosicionDe"/>, que es la misma ley.</para>
        '''
        ''' <para>Un miembro con un hijo YA puesto no se crea dos veces: se baja por ese hijo (en un nivel ordenado
        ''' cada miembro está a lo sumo una vez; el lector lo garantiza, <c>WbReader.vb:94-97</c> y
        ''' <c>WbMemberDefs.vb:338-339</c>). El hijo que el paso 1 ya probó no se vuelve a probar.</para>
        '''
        ''' <para>El nodo creado tiene que ser uno que la LECTURA encuentre con ese mismo tramo (<see cref="NombraA"/>,
        ''' que es la prueba de nombre y de firma de <c>WbNode.ProbarCandidatos</c>): si no —una unión de miembros
        ''' nombrada por su nombre, cuya rama por defecto se llama de otra forma— se deshace, igual que antes. Así no
        ''' se escribe nada que después no se pueda leer por la misma ruta.</para></summary>
        Private Function AsegurarPorMiembro(cur As WbNode, ctx As WbContext, pasos As String(), idx As Integer,
                                            tramo As String, yaProbado As WbNode, ramasVigentes As Boolean) As WbNode
            Dim miembros = MiembrosDe(cur, ctx)
            If miembros Is Nothing Then Return Nothing

            Dim candidatos = CandidatosDelTramo(miembros, tramo)
#If DEBUG Then
            ' El mutante de ParityGate canon-writer-repeated-members: la resolucion vieja, solo el PRIMER miembro que el tramo nombra.
            If candidatos.Count > 1 AndAlso Fo4GBufferConstants.GateMutantOn("writer-first-member") Then candidatos.RemoveRange(1, candidatos.Count - 1)
#End If
            For Each cand In candidatos
                Dim existente = HijoDelMiembro(cur, miembros, cand.Indice)
                If existente IsNot Nothing Then
                    ' El paso 1 ya bajó por él (o por su hoja, si es un subrecord de una sola hoja).
                    If existente Is yaProbado OrElse (yaProbado IsNot Nothing AndAlso yaProbado.Parent Is existente) Then Continue For
                    Dim r = Asegurar(existente, ctx, pasos, idx + 1, ramasVigentes)
                    If r IsNot Nothing Then Return r
                    Continue For
                End If

                Dim nuevo = cand.Crear.CreateRequired(ctx)
                If nuevo Is Nothing Then Continue For
                ' Primero los marcadores de su seccion (RN1), para que el miembro quede detras de ellos.
                Dim creados = AsegurarMarcadoresDeSeccion(cur, miembros, ctx, cand.Indice)
                nuevo.Parent = cur
                cur.InsertarHijo(PosicionDe(cur, miembros, cand.Indice), nuevo)
                creados.Add(nuevo)
                If NombraA(nuevo, tramo) Then
                    Dim r = Asegurar(nuevo, ctx, pasos, idx + 1, ramasVigentes)
                    ' La guarda de la relectura (RN2): lo creado se escribe solo si el lector lo vuelve a leer como
                    ' el mismo miembro.
                    If r IsNot Nothing AndAlso SeReleeComoElMismoMiembro(cur, ctx, creados) Then Return r
                End If
                For Each c In creados
                    cur.QuitarHijo(c)
                Next
            Next
            Return Nothing
        End Function

        '==========================================================================================
        ' RN1: las secciones de sexo de la RACE de Fallout 4 (decision del usuario del 14-dic, D-RN1).
        '==========================================================================================

        ''' <summary>Un miembro de la declaracion nombrado por su firma, el nombre de su valor y CUAL de los que
        ''' se llaman igual es (0 = el primero): los dos NAM0 de la cabeza se llaman igual, «Head Data Marker».</summary>
        Private Structure MiembroNombrado
            Public ReadOnly Firma As String
            Public ReadOnly Nombre As String
            Public ReadOnly Vez As Integer
            Public Sub New(firma As String, nombre As String, Optional vez As Integer = 0)
                Me.Firma = firma : Me.Nombre = nombre : Me.Vez = vez
            End Sub
        End Structure

        ''' <summary>Un grupo de secciones de sexo: TODOS sus marcadores, en el orden declarado, y el primer
        ''' miembro que ya no es del grupo. Los miembros del grupo son los declarados desde el primer marcador hasta
        ''' ese (excluido).</summary>
        Private Structure GrupoDeSecciones
            Public ReadOnly Juego As WbGame
            Public ReadOnly Registro As String
            Public ReadOnly Marcadores As MiembroNombrado()
            Public ReadOnly Hasta As MiembroNombrado
            Public Sub New(juego As WbGame, registro As String, marcadores As MiembroNombrado(), hasta As MiembroNombrado)
                Me.Juego = juego : Me.Registro = registro : Me.Marcadores = marcadores : Me.Hasta = hasta
            End Sub
        End Structure

        ''' <summary>⛔ LA TABLA UNICA de los grupos de secciones de sexo que el esquema de Fallout 4 declara APLANADOS.
        ''' Crear cualquier miembro de un grupo crea, en su posicion, los marcadores del grupo que falten.
        '''
        ''' <para><b>Por que hacen falta los marcadores.</b> En esas secciones el motor no sabe de que sexo es un
        ''' subregistro por su posicion sino por el ULTIMO marcador que leyo. <c>TESRace::Load</c>
        ''' (<c>Fallout4.exe 0x1406870D0</c>, ts <c>0x6A727FCC</c>; tabla de saltos de las ?NAM <c>0x140688316..333</c>,
        ''' volcado en <c>C:\RE-Tooling\docs\pre_s7_s7\re\race_nnam\tabla_sexo_race.txt</c>): MNAM pone el sexo en 0
        ''' (<c>0x14068844A..454</c>), FNAM en 1 (<c>0x140688433..440</c>), el sexo arranca en 0 (<c>0x1406872C6</c>,
        ''' <c>0x1406872E3</c>); la NNAM va a la estructura de ESE sexo (<c>0x14068865B</c>,
        ''' <c>[race + sexo*8 + 0x698]</c>) y la ANAM al esqueleto de ESE sexo (<c>0x140688267..28E</c>,
        ''' <c>[race + 0xC0 + sexo*0x30]</c>); NAM0 / NAM1 ponen el modo cabeza / cuerpo (<c>0x140687430</c>,
        ''' <c>0x1406873D3</c>). Un miembro de la seccion de la mujer escrito sin su FNAM lo carga el motor en el sexo del
        ''' marcador anterior, y el lector (<c>WbReader.vb:94-97</c>) y xEdit lo releen como el primer miembro de esa
        ''' firma: el del hombre.</para>
        '''
        ''' <para><b>Por que TODOS los marcadores del grupo y no solo los de la seccion.</b> Es lo que declara xEdit
        ''' donde la seccion SI es estructura, Skyrim: el esqueleto lleva <c>MNAM 'Male Marker'</c> y
        ''' <c>FNAM 'Female Marker'</c> obligatorios (<c>wbDefinitionsTES5.pas:9374</c>, <c>:9377</c>) y la cabeza es
        ''' una estructura con NAM0, «Male Head Data» (MNAM) y «Female Head Data» (NAM0 + FNAM), todo obligatorio
        ''' (<c>:9470-9494</c>): crear la cabeza crea los cuatro. Fallout 4 aplana lo mismo con comentarios
        ''' (<c>wbDefinitionsFO4.pas:11195-11200</c>, <c>:11266-11267</c> «Male head», <c>:11284-11286</c>
        ''' «Female head»). Corpus de Fallout 4 (121 RACE del Data, 14-dic, <c>out\race_nnam\corpus_secuencias_race.txt</c>):
        ''' el esqueleto trae los dos marcadores en 121 de 121 (<c>MNAM ANAM MODT FNAM ANAM MODT</c> 118, sin la ANAM de
        ''' la mujer 2, sin ninguna ANAM 1) y toda cabeza es <c>NAM0 MNAM … NAM0 FNAM …</c> (17 de 17). Y es lo que
        ''' necesita el lector: con solo <c>NAM0 FNAM</c>, ese NAM0 se relee como el del hombre (los dos se llaman igual)
        ''' y la guarda de la relectura no lo dejaria escribir.</para>
        '''
        ''' <para>Skyrim no tiene filas: su esquema ya declara esos marcadores obligatorios adentro de las estructuras, y
        ''' crear la estructura los trae.</para></summary>
        Private ReadOnly GruposDeSecciones As GrupoDeSecciones() = {
            New GrupoDeSecciones(WbGame.Fallout4, "RACE",
                                 {New MiembroNombrado("MNAM", "Male Marker"), New MiembroNombrado("FNAM", "Female Marker")},
                                 New MiembroNombrado("NAM2", "Marker NAM2 #1")),
            New GrupoDeSecciones(WbGame.Fallout4, "RACE",
                                 {New MiembroNombrado("NAM0", "Head Data Marker", 0), New MiembroNombrado("MNAM", "Male Data Marker"),
                                  New MiembroNombrado("NAM0", "Head Data Marker", 1), New MiembroNombrado("FNAM", "Female Data Marker")},
                                 New MiembroNombrado("NAM8", "Morph Race"))
        }

        ''' <summary>El indice del miembro nombrado en la declaracion, o -1.</summary>
        Private Function IndiceDelNombrado(miembros As WbMemberDef(), m As MiembroNombrado) As Integer
            Dim vista = 0
            For i = 0 To miembros.Length - 1
                Dim sd = TryCast(miembros(i), WbSubrecordDef)
                If sd Is Nothing OrElse Not String.Equals(sd.Signature, m.Firma, StringComparison.Ordinal) Then Continue For
                If sd.Value Is Nothing OrElse Not String.Equals(sd.Value.Name, m.Nombre, StringComparison.Ordinal) Then Continue For
                If vista = m.Vez Then Return i
                vista += 1
            Next
            Return -1
        End Function

        ''' <summary>Los indices de los marcadores del grupo de secciones al que pertenece el miembro
        ''' <paramref name="indice"/> de la RAIZ de un record (salvo el mismo, si es un marcador), en el orden declarado;
        ''' vacio si el miembro no es de ningun grupo de <see cref="GruposDeSecciones"/>. Es la UNICA lectura de la tabla:
        ''' la usa el escritor y la usa el gate (ParityGate canon-writer-repeated-members) para su oraculo.
        ''' <para>⛔ Una fila que no resuelve contra la declaracion (un esquema regenerado que cambio un nombre) TIRA:
        ''' seguir sin marcadores seria volver al defecto en silencio.</para></summary>
        Friend Function MarcadoresDelGrupo(game As WbGame, registro As String, miembros As WbMemberDef(), indice As Integer) As Integer()
            For Each g In GruposDeSecciones
                If g.Juego <> game OrElse Not String.Equals(g.Registro, registro, StringComparison.Ordinal) Then Continue For
                Dim marcas = g.Marcadores.Select(Function(m) IndiceDelNombrado(miembros, m)).ToArray()
                Dim hasta = IndiceDelNombrado(miembros, g.Hasta)
                If marcas.Any(Function(k) k < 0) OrElse hasta < 0 Then
                    Throw New InvalidOperationException(
                        $"WbEdit.GruposDeSecciones: la fila de {g.Registro} ({String.Join(", ", g.Marcadores.Select(Function(m) m.Firma & " '" & m.Nombre & "'"))}) " &
                        "no resuelve contra la declaracion del esquema.")
                End If
                If indice < marcas(0) OrElse indice >= hasta Then Continue For
                Return marcas.Where(Function(k) k <> indice).ToArray()
            Next
            Return Array.Empty(Of Integer)()
        End Function

        ''' <summary>Crea, en su posicion, los marcadores que falten del grupo de secciones al que pertenece el miembro
        ''' <paramref name="indice"/> (<see cref="MarcadoresDelGrupo"/>). Devuelve los nodos que creo, para poder
        ''' deshacerlos. Solo en la raiz de un record; en cualquier otro nivel, nada.</summary>
        Private Function AsegurarMarcadoresDeSeccion(cur As WbNode, miembros As WbMemberDef(), ctx As WbContext,
                                                     indice As Integer) As List(Of WbNode)
            Dim creados As New List(Of WbNode)
            If Not TypeOf cur.Def Is WbRootDef OrElse ctx Is Nothing Then Return creados
            For Each k In MarcadoresDelGrupo(ctx.Game, ctx.RecordSignature, miembros, indice)
                If HijoDelMiembro(cur, miembros, k) IsNot Nothing Then Continue For
                Dim marca = miembros(k).CreateRequired(ctx)
                marca.Parent = cur
                cur.InsertarHijo(PosicionDe(cur, miembros, k), marca)
                creados.Add(marca)
            Next
            Return creados
        End Function

        '==========================================================================================
        ' RN2: la guarda de la relectura (decision del usuario del 14-dic).
        '==========================================================================================

        ''' <summary>⛔ True si, al guardar, el LECTOR vuelve a leer el record con cada miembro donde esta.
        '''
        ''' <para><b>Por que.</b> Crear un miembro en su posicion no alcanza: el lector asigna cada subregistro al
        ''' primer miembro, desde su cursor, que puede con el (<c>WbReader.vb:94-97</c>, <c>WbMemberDefs.vb:333-339</c>
        ''' y <c>:436</c>; xEdit, <c>TwbMainRecord.DoInit</c>, lo mismo). La capa «Layer Three» de un WATR de Skyrim
        ''' sin las dos anteriores, las variantes «Brow» de MPAV sin la «Nose», la SNAM «Marker Parameters» de TERM sin
        ''' nada entre ella y la «Looping Sound», un sprite de LENS sin la DNAM del radio… se releen como OTRO miembro.
        ''' Inventar los anteriores con valores por defecto seria escribir datos que nadie pidio: la decision del
        ''' usuario (14-dic, D-RN2) es NO escribir.</para>
        '''
        ''' <para><b>Como.</b> No hay una segunda copia de la ley del cursor: se EMITE una copia del record
        ''' (<c>WbMemberDef.Emit</c>, lo mismo que graba) y se la vuelve a leer con EL lector
        ''' (<see cref="WbReader.Parse"/>). Se compara, en preorden, el MIEMBRO de cada nodo que emite algo
        ''' (<see cref="MiembrosEnPreorden"/>). Es el record entero y no solo el nivel: un subregistro creado adentro
        ''' de un elemento de arreglo puede hacer que el lector corte el arreglo y lo tome un miembro de ARRIBA. La copia
        ''' es para que la emision no le toque nada al arbol (el arreglo actualiza su contador al emitir); el contexto es
        ''' el de comparar (<see cref="WbContext.ParaComparar"/>), con los pendientes permitidos SOLO en esa copia: esos
        ''' bytes no salen de aca.</para>
        '''
        ''' <para><b>Cuando corre.</b> Solo si la primera firma que emite alguno de los nodos creados la puede tomar
        ''' OTRO miembro de su nivel o de un nivel de arriba (<see cref="PuedeTomarlaOtroMiembro"/>): si no, ningun
        ''' lector puede asignarla a otro y la conducta y el costo quedan como estaban. Sin la raiz del record a la vista
        ''' (un subarbol suelto) no hay que releer y no se juzga.</para></summary>
        Private Function SeReleeComoElMismoMiembro(cur As WbNode, ctx As WbContext, creados As IList(Of WbNode)) As Boolean
            If ctx Is Nothing Then Return True
            Dim raiz = cur
            While raiz.Parent IsNot Nothing
                raiz = raiz.Parent
            End While
            If Not TypeOf raiz.Def Is WbRootDef Then Return True

            Dim chocan = False
            For Each c In creados
                Dim firma = PrimeraFirma(c)
                If firma IsNot Nothing AndAlso PuedeTomarlaOtroMiembro(c, ctx, firma) Then chocan = True : Exit For
            Next
            If Not chocan Then Return True

            Dim def = WbSchema.Get(ctx.Game, ctx.RecordSignature)
            If def Is Nothing Then Return False
            Dim w = ctx.ParaComparar()
            w.AllowPendingSubrecords = True
            Dim copia = raiz.Clonar()
            Dim cuerpo As Byte()
            Using ms As New System.IO.MemoryStream()
                Using bw As New System.IO.BinaryWriter(ms)
                    For Each c In copia.Children
                        CType(c.Def, WbMemberDef).Emit(c, bw, w)
                    Next
                End Using
                cuerpo = ms.ToArray()
            End Using

            Dim leido As WbNode
            Try
                Dim rec As New PluginRecord With {
                    .Header = New RecordHeader With {.Signature = ctx.RecordSignature, .Version = ctx.FormVersion, .Flags = ctx.RecordFlags},
                    .Subrecords = PluginReader.ParseSubrecords(cuerpo),
                    .SourcePluginIsLocalized = ctx.Localized,
                    .SourcePluginTranslatableEncoding = ctx.TranslatableEncoding
                }
                ' El mismo resolvedor de firmas que tuvo la lectura: hay decisores que eligen rama segun A QUE apunta un FormID.
                leido = WbReader.Parse(def, rec, New WbContext(ctx.Game) With {.ResolveSignature = ctx.ResolveSignature})
            Catch ex As Exception
                ' Lo que el lector no puede volver a leer tampoco se escribe.
                Return False
            End Try

            Dim antes = MiembrosEnPreorden(raiz, ctx)
            Dim despues = MiembrosEnPreorden(leido, ctx)
            If antes.Count <> despues.Count Then Return False
            For i = 0 To antes.Count - 1
                If Not Object.Equals(antes(i), despues(i)) Then Return False
            Next
            Return True
        End Function

        ''' <summary>La firma del primer subregistro que emite el nodo (el mismo, o el primero de su subarbol en
        ''' orden: la emision sigue el orden de los hijos), o Nothing si no emite ninguno.</summary>
        Private Function PrimeraFirma(n As WbNode) As String
            For Each x In n.Walk()
                If TypeOf x.Def Is WbSubrecordDef OrElse TypeOf x.Def Is WbPassthroughDef Then Return x.Signature
            Next
            Return Nothing
        End Function

        ''' <summary>Algun miembro distinto del de este nodo, en su nivel o en uno de ARRIBA, puede tomar esa firma
        ''' (<c>CollectSignatures</c>: lo que el miembro acepta en cualquier punto de su corrida).</summary>
        Private Function PuedeTomarlaOtroMiembro(n As WbNode, ctx As WbContext, firma As String) As Boolean
            Dim hijo = n
            While hijo.Parent IsNot Nothing
                Dim nivel = hijo.Parent
                Dim ms = MiembrosDe(nivel, ctx)
                If ms IsNot Nothing Then
                    Dim propio = IndiceDelHijo(ms, hijo)
                    For i = 0 To ms.Length - 1
                        If i = propio Then Continue For
                        Dim s As New HashSet(Of String)(StringComparer.Ordinal)
                        ms(i).CollectSignatures(s)
                        If s.Contains(firma) Then Return True
                    Next
                End If
                hijo = nivel
            End While
            Return False
        End Function

        ''' <summary>En preorden, el MIEMBRO de la declaracion de cada nodo de miembro que emite algo: el que le da su
        ''' nivel (<see cref="IndiceDelHijo"/>: la rama de una union de miembros cuenta como la union, porque la rama la
        ''' decide el decisor y no la posicion), el elemento de su arreglo, o —un subregistro que la declaracion no
        ''' ubico— su firma. Los nodos de VALOR (adentro de un subregistro) no cuentan: no los asigna el cursor.
        ''' <para>Friend: es tambien la comparacion de ParityGate canon-create-reads-back (un record nuevo se relee igual).</para></summary>
        Friend Function MiembrosEnPreorden(raiz As WbNode, ctx As WbContext) As List(Of Object)
            Dim salida As New List(Of Object)
            Dim pila As New Stack(Of WbNode)()
            For i = raiz.ChildCount - 1 To 0 Step -1
                pila.Push(raiz.Children(i))
            Next
            While pila.Count > 0
                Dim n = pila.Pop()
                If Not TypeOf n.Def Is WbMemberDef OrElse PrimeraFirma(n) Is Nothing Then Continue While
                salida.Add(MiembroDe(n, ctx))
                If TypeOf n.Def Is WbSubrecordDef OrElse TypeOf n.Def Is WbPassthroughDef Then Continue While
                For i = n.ChildCount - 1 To 0 Step -1
                    pila.Push(n.Children(i))
                Next
            End While
            Return salida
        End Function

        ''' <summary>El miembro de la declaracion al que corresponde un nodo de miembro (ver
        ''' <see cref="MiembrosEnPreorden"/>).</summary>
        Private Function MiembroDe(n As WbNode, ctx As WbContext) As Object
            If TypeOf n.Def Is WbPassthroughDef Then Return "passthrough:" & n.Signature
            Dim p = n.Parent
            If p IsNot Nothing Then
                Dim ms = MiembrosDe(p, ctx)
                If ms IsNot Nothing Then
                    Dim k = IndiceDelHijo(ms, n)
                    If k >= 0 Then Return ms(k)
                End If
                Dim arr = TryCast(p.Def, WbRArrayDef)
                If arr IsNot Nothing Then Return arr.Element
            End If
            Return n.Def
        End Function

        ''' <summary>La <c>Def</c> de la rama que el DECISOR elige para esa union con el estado ACTUAL del
        ''' record, SIN materializar nada. <c>Nothing</c> si el nodo no es una union, si no tiene padre o si
        ''' el decisor sale de rango.
        ''' <para>⛔ ES DISTINTA DE MIRAR EL HIJO PUESTO. El arbol se materializa al parsear o al crear, no
        ''' de forma perezosa: un elemento recien agregado tiene la rama que correspondia cuando su
        ''' discriminador valia cero, y sigue teniendola despues de que alguien escriba el discriminador.
        ''' Leer el hijo devuelve esa rama RANCIA; esta funcion devuelve la que corresponde AHORA.</para>
        ''' <para>Existe para poder MEDIR sin tocar: un instrumento que llamara a
        ''' <see cref="AsegurarRamaVigente"/> para averiguarlo estaria cambiando el arbol que mide.</para></summary>
        Public Function RamaQueElDecisorElige(nodo As WbNode, ctx As WbContext) As WbDef
            If nodo Is Nothing Then Return Nothing
            Dim un = TryCast(nodo.Def, WbUnionDef)
            If un Is Nothing OrElse un.Decider Is Nothing Then Return Nothing
            If nodo.Parent Is Nothing Then Return Nothing
            Dim idx = un.Decider(ctx, Nothing, 0, 0, nodo.Parent)
            If idx < 0 OrElse idx >= un.Members.Length Then Return Nothing
            Return un.Members(idx)
        End Function

        ''' <summary>⛔ LA RAMA VIGENTE DE UNA UNIÓN, SIN NOMBRE DE RAMA DE POR MEDIO: le vuelve a
        ''' preguntar al decisor qué rama corresponde AHORA y la materializa si el árbol tiene otra.
        ''' Devuelve la hoja de la rama vigente, o <c>Nothing</c> si no se pudo asegurar.
        '''
        ''' <para>POR QUÉ EXISTE, y no alcanzaba con <see cref="ReevaluarAlternativa"/>. Esa se llama
        ''' desde <c>Asegurar</c> DESPUÉS del paso que pregunta «¿el tramo nombra al nodo en el que ya
        ''' estamos?», y ese paso GANA. Entonces, en una unión cuya rama se llama IGUAL que la unión, la
        ''' re-decisión NUNCA corre: la escritura aterriza en la rama VIEJA y el llamador recibe
        ''' <c>True</c>. Medido sobre los dos esquemas generados: de 502 uniones declaradas, <b>161 tienen
        ''' una rama homónima</b> (32 %), y 78 de ésas son de clase <c>Fid</c>. Las dos del <c>CTDA</c> son
        ''' <c>Reference</c> y <c>Parameter #3</c>.</para>
        '''
        ''' <para>⛔ Y para una rama <c>Fid</c> el daño no es de interpretación sino de REFERENCIA: un
        ''' FormID escrito en un nodo cuya def es <c>WbIntegerDef</c> no lo ve
        ''' <see cref="WbFormIdWalker"/> —cuya garantía es estructural, por la def y no por el nombre—,
        ''' así que no se remapea al índice de master del archivo destino y no entra en la pasada que
        ''' DESCUBRE los masters. Resultado: la referencia apunta a otro record y la lista de masters sale
        ''' corta.</para>
        '''
        ''' <para>LA INVARIANTE ES «el hijo actual no es <c>Members(idx)</c>», no «el índice cambió».
        ''' Un árbol ya escrito por la puerta rota tiene un hijo cuya def NO es la de su
        ''' <c>UnionBranch</c>, con el índice coincidiendo; con la guarda por índice no se repararía nada
        ''' y la escritura siguiente volvería a caer en el hijo viejo. Con esta invariante la función
        ''' además CURA lo que la sesión ya corrompió.</para>
        '''
        ''' <para>Un nodo que NO es una unión se devuelve tal cual: así el llamador puede pasar cada nodo
        ''' de una ruta sin saber cuáles son uniones.</para>
        '''
        ''' <para>⛔ SE NIEGA si el nodo todavía no está cableado a su padre: el decisor busca los
        ''' discriminadores entre los HERMANOS (<c>Sibling(parent, …)</c>), y sin padre no los encuentra,
        ''' devuelve 0 y se materializaría la rama 0 — silenciosamente la equivocada.</para>
        '''
        ''' <para>Es ADITIVA a propósito: no cambia la conducta de ningún llamador de
        ''' <c>Escribir</c>/<c>PonerPresencia</c>/<c>Asegurar</c>. Reordenar los pasos de
        ''' <c>Asegurar</c> —que arreglaría las 161 uniones de una vez— es alcance de las DOS
        ''' aplicaciones y de todos los records, y quedó como ola aparte con su propio A/B por decisión
        ''' del usuario.</para></summary>
        Public Function AsegurarRamaVigente(nodo As WbNode, ctx As WbContext) As WbNode
            If nodo Is Nothing Then Return Nothing
            Dim un = TryCast(nodo.Def, WbUnionDef)
            If un Is Nothing OrElse un.Decider Is Nothing Then Return nodo

            ' Ver el ⛔ del doc: sin padre el decisor no ve los discriminadores y contestaría 0.
            If nodo.Parent Is Nothing Then Return Nothing

            Dim idx = un.Decider(ctx, Nothing, 0, 0, nodo.Parent)
            If idx < 0 OrElse idx >= un.Members.Length Then Return Nothing
            Dim elegida = un.Members(idx)
            If elegida Is Nothing Then Return Nothing

            ' La invariante: el hijo que está puesto tiene que ser el de ESTA rama. Se compara la `Def`
            ' por REFERENCIA porque las `Def` del esquema son instancias compartidas, una por rama.
            If nodo.ChildCount = 1 AndAlso nodo.Children(0).Def Is elegida Then
                nodo.UnionBranch = idx
                Return nodo.Children(0)
            End If

            Dim nuevo = elegida.CreateDefault(ctx)
            If nuevo Is Nothing Then Return Nothing
            nuevo.Parent = nodo
            nodo.LimpiarHijos()
            nodo.AddChild(nuevo)
            nodo.UnionBranch = idx
            Return nuevo
        End Function

        ''' <summary>Asegura la ruta y, en cada nodo de UNIÓN del camino, deja puesta la rama que el
        ''' decisor elige AHORA (<see cref="AsegurarRamaVigente"/>). Devuelve el nodo final.
        ''' <para>⛔ La ruta NO nombra ramas. Eso es el punto: nombrarlas es lo que hacía que
        ''' <c>Asegurar</c> las reconociera por nombre —y lo que rompía cuando el nombre de la rama era el
        ''' de la unión—. Acá la rama la elige el DECISOR, que es de quien es la ley; el llamador sólo
        ''' dice hasta qué campo quiere llegar.</para>
        ''' <para>Una ruta que termina EN la unión devuelve la hoja de su rama vigente, que es lo que
        ''' <see cref="HojaEditable"/> va a escribir.</para>
        '''
        ''' <para>⛔⛔ EL <c>Nothing</c> DE ESTA FUNCIÓN SIGNIFICA «NO ESCRIBÍ, Y PUEDE QUE ADEMÁS HAYA
        ''' REEMPLAZADO UNA RAMA». <see cref="AsegurarRamaVigente"/> hace <c>LimpiarHijos</c> +
        ''' <c>AddChild</c> ANTES de que el resto de la ruta se resuelva, y no hay marcha atrás: si un
        ''' tramo posterior falla, la rama vieja ya se destruyó con su dato. Es un contrato PEOR que el
        ''' de <c>EnsureFieldPath</c>, que al fallar deshacía el miembro que él mismo había creado, y
        ''' por eso se escribe: es la diferencia entre un <c>False</c> que el llamador puede ignorar y
        ''' uno que no.</para>
        '''
        ''' <para>Para las rutas del <c>CTDA</c> es inalcanzable, y se puede decir por qué: son de DOS
        ''' tramos, y en un <c>StructV</c> de tamaño fijo los miembros SIEMPRE están — los 263.461
        ''' <c>CTDA</c> de los dos corpus miden 32 bytes, así que el paso que crea un miembro que falta
        ''' no se alcanza nunca.</para>
        '''
        ''' <para>⛔ La ruta va ENTERA a <c>Asegurar</c> (con <c>ramasVigentes</c>), con su backtracking: hasta el
        ''' 14-dic iba tramo por tramo, y un tramo resuelto SUELTO no puede elegir entre dos miembros de la misma
        ''' firma —«NNAM» de «NNAM\Female Neck Fat Adjustments Scale\X» tomaba la NNAM del hombre—. La rama vigente
        ''' se sigue dejando en cada nodo del camino, en el mismo momento: al llegar a él y antes del tramo que
        ''' sigue. Lo que cambia es sólo que un camino que no llega se deja y se prueba el siguiente, como en
        ''' <see cref="EnsureFieldPath"/>; lo que el camino abandonado había creado se deshace, pero una rama que
        ''' <see cref="AsegurarRamaVigente"/> ya reemplazó en un nodo EXISTENTE del camino queda reemplazada (el
        ''' ⛔⛔ de arriba vale igual: es la rama que el decisor elige para ese nodo, no una ajena).</para></summary>
        Public Function AsegurarRutaConRamasVigentes(raiz As WbNode, ctx As WbContext, ruta As String) As WbNode
            If raiz Is Nothing OrElse String.IsNullOrEmpty(ruta) Then Return Nothing
            Dim cur = AsegurarRamaVigente(raiz, ctx)
            If cur Is Nothing Then Return Nothing
            ' La ruta ENTERA a la resolución única, con la rama vigente en cada nodo al que llega (ver
            ' `Asegurar`). Antes iba tramo por tramo, cada uno resuelto SUELTO: en un nivel con dos miembros
            ' de la misma firma el tramo de firma tomaba el primero sin mirar el resto de la ruta.
            Return Asegurar(cur, ctx, PasosDe(ruta), 0, ramasVigentes:=True)
        End Function

        ''' <summary>Vuelve a decidir qué rama de una alternativa corresponde, y la cambia si hace falta.
        '''
        ''' <para>La rama la elige otro campo del record. Al armar un elemento nuevo ese campo todavía
        ''' vale cero, así que queda la rama por defecto; cuando después se le pone el valor real, la
        ''' rama ya no es la que corresponde y escribir en ella no tiene dónde aterrizar — sin error y
        ''' sin aviso.</para>
        '''
        ''' <para>Sólo cambia la rama si la que decide el discriminador ES la que se está pidiendo: así
        ''' no puede reescribir una rama que ya tiene dato bueno.</para></summary>
        Private Function ReevaluarAlternativa(nodo As WbNode, ctx As WbContext, tramo As String) As WbNode
            Dim un = TryCast(nodo.Def, WbUnionDef)
            If un Is Nothing OrElse un.Decider Is Nothing Then Return Nothing

            Dim idx = un.Decider(ctx, Nothing, 0, 0, nodo.Parent)
            If idx < 0 OrElse idx >= un.Members.Length Then Return Nothing
            If idx = nodo.UnionBranch Then Return Nothing

            Dim elegida = un.Members(idx)
            If elegida Is Nothing OrElse Not String.Equals(elegida.Name, tramo, StringComparison.Ordinal) Then Return Nothing

            Dim nuevo = elegida.CreateDefault(ctx)
            If nuevo Is Nothing Then Return Nothing
            nuevo.Parent = nodo
            nodo.LimpiarHijos()
            nodo.AddChild(nuevo)
            nodo.UnionBranch = idx
            Return nuevo
        End Function

        ''' <summary>Ese tramo es el nombre o la firma del nodo mismo.</summary>
        Private Function NombraA(n As WbNode, tramo As String) As Boolean
            If String.Equals(n.Signature, tramo, StringComparison.Ordinal) Then Return True
            Return n.Def IsNot Nothing AndAlso String.Equals(n.Def.Name, tramo, StringComparison.Ordinal)
        End Function

        ''' <summary>Los miembros que la declaración le da a este nodo, o Nothing si no es un nodo con
        ''' miembros de subrecord.</summary>
        Private Function MiembrosDe(nodo As WbNode, ctx As WbContext) As WbMemberDef()
            Dim st = TryCast(nodo.Def, WbRStructDef)
            If st IsNot Nothing Then Return st.Members
            If TypeOf nodo.Def Is WbRootDef Then
                If ctx Is Nothing Then Return Nothing
                Dim d = WbSchema.Get(ctx.Game, ctx.RecordSignature)
                Return d?.Members
            End If
            Return Nothing
        End Function

        ''' <summary>TODOS los miembros de este nivel que se llaman o se firman así, en el orden en que la búsqueda
        ''' los prueba: primero los que coinciden directamente (por firma de subrecord o por nombre), en el orden
        ''' de la declaración; después las uniones de miembros que tienen una rama con esa firma. Por cada uno, el
        ''' índice del miembro (su posición) y la definición que se crea si falta.
        ''' <para>El primero de la lista es el que antes era el ÚNICO (el primer índice que coincidía): en un nivel
        ''' sin firmas repetidas no cambia nada.</para>
        ''' <para>Una unión de miembros no crea nivel: la firma que se busca puede ser la de una de sus ramas. Lo
        ''' que se crea es ESA rama —el nodo que deja la lectura de una unión es el de la rama elegida
        ''' (<see cref="IndiceDelHijo"/>)—, no la rama por defecto de la unión, que puede tener otra firma.</para></summary>
        Private Function CandidatosDelTramo(miembros As WbMemberDef(), nombreOFirma As String) As List(Of (Indice As Integer, Crear As WbMemberDef))
            Dim salida As New List(Of (Indice As Integer, Crear As WbMemberDef))
            For i = 0 To miembros.Length - 1
                Dim m = miembros(i)
                Dim sd = TryCast(m, WbSubrecordDef)
                If (sd IsNot Nothing AndAlso String.Equals(sd.Signature, nombreOFirma, StringComparison.Ordinal)) OrElse
                   (Not String.IsNullOrEmpty(m.Name) AndAlso String.Equals(m.Name, nombreOFirma, StringComparison.Ordinal)) Then
                    salida.Add((i, m))
                End If
            Next
            For i = 0 To miembros.Length - 1
                Dim un = TryCast(miembros(i), WbRUnionDef)
                If un Is Nothing Then Continue For
                For Each rama In un.Members
                    Dim sd = TryCast(rama, WbSubrecordDef)
                    If sd IsNot Nothing AndAlso String.Equals(sd.Signature, nombreOFirma, StringComparison.Ordinal) Then
                        salida.Add((i, rama))
                        Exit For
                    End If
                Next
            Next
            Return salida
        End Function

        ''' <summary>El hijo de este nivel que es del miembro <paramref name="indice"/>, o Nothing. Es la
        ''' identidad que usa <see cref="PosicionDe"/> (<see cref="IndiceDelHijo"/>), no la firma.</summary>
        Private Function HijoDelMiembro(nodo As WbNode, miembros As WbMemberDef(), indice As Integer) As WbNode
            For Each c In nodo.Children
                If IndiceDelHijo(miembros, c) = indice Then Return c
            Next
            Return Nothing
        End Function

        ''' <summary>Dónde insertar el miembro nuevo: delante del primer hijo que venga DESPUÉS en la
        ''' declaración.
        ''' <para>Un hijo que no se puede ubicar NO corta: hay estructuras que se leen aplanadas, y su
        ''' contenido queda como hijo directo sin ser un miembro de este nivel. Tirar acá haría que
        ''' escribir CUALQUIER campo de un record que traiga una de esas estructuras fallara entero.
        ''' Se lo saltea: no dice nada sobre dónde va el nuevo.</para></summary>
        Private Function PosicionDe(nodo As WbNode, miembros As WbMemberDef(), idx As Integer) As Integer
            For c = 0 To nodo.Children.Count - 1
                Dim i = IndiceDelHijo(miembros, nodo.Children(c))
                If i < 0 Then Continue For
                If i > idx Then Return c
            Next
            Return nodo.Children.Count
        End Function

        ''' <summary>A qué miembro corresponde un hijo, o -1.
        ''' <para>Mira DENTRO de las uniones de subrecords: al leer una unión el nodo que queda es el del
        ''' miembro elegido, no uno de la unión.</para></summary>
        Private Function IndiceDelHijo(miembros As WbMemberDef(), child As WbNode) As Integer
            For i = 0 To miembros.Length - 1
                If miembros(i) Is child.Def Then Return i
                Dim u = TryCast(miembros(i), WbRUnionDef)
                If u IsNot Nothing Then
                    For Each um In u.Members
                        If um Is child.Def Then Return i
                    Next
                End If
            Next
            Return -1
        End Function

        ''' <summary>Se asegura de que exista el subrecord <paramref name="sig"/> de nivel superior,
        ''' insertándolo en la POSICIÓN que le corresponde si falta: la que dicta el orden de
        ''' <c>WbRecordDef.Members</c>, es decir el orden con el que se declaró el record.
        ''' <para>Así el orden de los subrecords deja de ser una secuencia de llamadas que hay que
        ''' mantener idéntica en cada emisor: es un dato de la declaración.</para>
        ''' <para>Devuelve el nodo (existente o nuevo), o Nothing si el esquema no declara esa firma
        ''' como miembro de nivel superior.</para></summary>
        Public Function EnsureSubrecord(root As WbNode, def As WbRecordDef, sig As String, ctx As WbContext) As WbNode
            Dim existing = root.BySignature(sig)
            If existing IsNot Nothing Then Return existing

            Dim memberIdx = -1
            For i = 0 To def.Members.Length - 1
                Dim sd = TryCast(def.Members(i), WbSubrecordDef)
                If sd IsNot Nothing AndAlso String.Equals(sd.Signature, sig, StringComparison.Ordinal) Then
                    memberIdx = i
                    Exit For
                End If
            Next
            If memberIdx < 0 Then Return Nothing

            Return InsertarEnPosicionDeclarada(root, def, def.Members(memberIdx).CreateRequired(ctx))
        End Function

        ''' <summary>Mete un nodo YA ARMADO en la posición que su declaración le asigna entre los hijos
        ''' de la raíz: delante del primer hijo cuyo miembro venga DESPUÉS en <c>WbRecordDef.Members</c>.
        ''' Devuelve el mismo nodo.
        '''
        ''' <para>Es la mitad reusable de <see cref="EnsureSubrecord"/>. Se extrajo porque hay un segundo
        ''' dueño que NO puede direccionar por firma: <c>CanonHerencia.Materializar</c> injerta los
        ''' miembros del TERMINAL, y su llave es <c>Def.Name</c> —los armatures, el modelo masculino y las
        ''' keywords cuelgan de contenedores SIN firma (<c>Models</c>/<c>Armature</c>, <c>Male</c>,
        ''' <c>Keywords</c>)—. Injertaba al final, y el final es el lugar equivocado: la DEF de ARMO
        ''' declara <c>TNAM</c> y <c>APPR</c> DESPUÉS de todo lo heredado
        ''' (<c>wbDefinitionsFO4.pas:5840-5842</c>), y en Skyrim <c>DATA</c> del hijo va después de
        ''' <c>Armature</c>/<c>Keywords</c>/<c>DESC</c> (<c>wbDefinitionsTES5.pas:4085-4090</c>). Al releer
        ''' esa salida, el cursor de miembros de <see cref="WbReader"/> —MONÓTONO, y ARMO no es
        ''' <c>AllowUnordered</c>— manda a <c>WbPassthroughDef</c> todo lo que viene después
        ''' (<c>WbReader.vb:85-90</c>): la armadura pierde armatures, slots, keywords y raza al recargar, y
        ''' re-guardarla TIRA (<c>WbReader.vb:192-204</c>).</para>
        '''
        ''' <para>⛔ TIRA si el nodo no corresponde a ningún miembro del record, y TIRA si no puede ubicar
        ''' a un hijo que ya está. Lo segundo es la misma falla ruidosa de siempre y por el mismo motivo:
        ''' si no se sabe dónde está parado lo que ya hay, tampoco se sabe dónde va lo nuevo, y tratar "no
        ''' lo encontré" como "va al final" deja el record corrupto en silencio. En un ARMO de Skyrim sin
        ''' <c>DESC</c>, el <c>DESC</c> terminaba en la posición 2 (<c>EDID DESC BODT RNAM DATA DNAM</c>) y
        ''' al releer esa salida se descartaban BODT, RNAM, DATA y DNAM.</para>
        '''
        ''' <para>⛔ CON UNA EXCEPCIÓN, Y ES DE CAUSA CONOCIDA: un <see cref="WbPassthroughDef"/> NO es un
        ''' hijo que no se pudo identificar — es un hijo que <b>por construcción</b> no tiene miembro. El
        ''' lector fabrica su def en el acto (<c>WbReader.vb:68</c>, <c>:77</c>, <c>:88</c>) y esa instancia
        ''' no está ni puede estar en <c>def.Members</c>, así que <see cref="MemberIndexOf"/> —que compara
        ''' por REFERENCIA— da −1 siempre. Se lo SALTEA: no dice nada sobre dónde va el nuevo, exactamente
        ''' igual que hace <see cref="PosicionDe"/>, el gemelo de este bucle, desde que existe.</para>
        '''
        ''' <para><b>Por qué saltearlo y no tirar</b>, con cita de las dos autoridades:</para>
        ''' <list type="number">
        ''' <item><b>xEdit</b> (<c>TwbMainRecord.DoInit</c>, <c>wbImplementation.pas:10545-10580</c> y
        ''' <c>:10640-10660</c>): un subrecord inesperado o fuera de orden se REPORTA
        ''' (<c>wbProgressCallback('Error: record … contains unexpected (or out of order) subrecord …')</c>),
        ''' marca <c>FoundError</c> y hace <c>Inc(CurrentRecPos); Continue;</c> — el elemento QUEDA en
        ''' <c>cntElements</c>, sin Def y sin SortOrder, y <b>el resto del record se procesa normal. No
        ''' tira y no aborta el record.</b></item>
        ''' <item><b>El motor</b>: la rama de herencia copia un conjunto CERRADO de componentes
        ''' (<c>Fallout4.exe 0x1404626A0</c>, rama viva <c>0x14046276F</c>–<c>0x1404628D5</c>, 13;
        ''' <c>SkyrimSE.exe 0x14027E780</c>, <c>0x14027E837</c>–<c>0x14027E95E</c>, 12 — la tabla está en
        ''' <see cref="CanonHerencia.MiembrosHeredados"/>). Un subrecord que el esquema no declara no está
        ''' en ese conjunto: <b>ni se hereda ni puede impedir la copia</b>. No hace falta dirección nueva;
        ''' la lista cerrada ya citada lo resuelve.</item>
        ''' <item><b>El lector, acá</b>: ya declara al passthrough un HALLAZGO reportado que "se conserva
        ''' sin interpretar" (<c>WbReader.vb:23-24</c> y <c>:156-163</c>), no un fatal.</item>
        ''' </list>
        '''
        ''' <para>Qué NO cambia: el guardado. <c>WbPassthroughDef.Emit</c> (<c>WbReader.vb:192-204</c>)
        ''' sigue tirando salvo <c>AllowPendingSubrecords</c>, así que un record con un passthrough sigue
        ''' siendo INEMITIBLE. Lo que se destraba es la LECTURA — el render y el bake, que llegan acá por
        ''' <c>CanonHerencia.Materializar</c> y no atrapan nada
        ''' (<c>NpcMeshCollector:389</c>, <c>NpcMaterialResolver:373</c>).</para>
        '''
        ''' <para>El orden declarado se preserva y es demostrable: <c>insertAt</c> pasa a ser el índice del
        ''' primer hijo IDENTIFICABLE cuyo miembro viene después. Los passthrough anteriores quedan antes
        ''' del injerto y los posteriores después, y entre miembros declarados no cambia nada. Con
        ''' <c>[EDID(0), ZZZZ(−1), BOD2(8)]</c> e injerto del miembro 5 queda
        ''' <c>[EDID, ZZZZ, nuevo, BOD2]</c>.</para>
        '''
        ''' <para><b>Medido</b> (2026-09-01, gate <c>OutfitDraftSaveGate</c>, M1): ARMO con un hijo de
        ''' primer nivel que la DEF no ubica = <b>0 de 1.067</b> en el orden de carga de FO4 (71 plugins) y
        ''' <b>0 de 4.222</b> en el de SSE (98 plugins). O sea que el throw no era alcanzable sobre los
        ''' datos del usuario: esto es para los plugins de TERCEROS, que es a quienes se distribuye la
        ''' app.</para></summary>
        Public Function InsertarEnPosicionDeclarada(root As WbNode, def As WbRecordDef, nodo As WbNode) As WbNode
            Dim memberIdx = MemberIndexOf(def, nodo)
            If memberIdx < 0 Then
                Throw New InvalidOperationException(
                    $"InsertarEnPosicionDeclarada: el nodo '{If(nodo.Signature, nodo.Def?.Name)}' no " &
                    $"corresponde a ningún miembro de {def.Signature}, así que no tiene posición declarada.")
            End If

            Dim insertAt = root.Children.Count
            For c = 0 To root.Children.Count - 1
                ' ⛔ El passthrough se saltea ANTES de preguntar el índice: su −1 no es una falla de
                ' identificación, es su definición. Preguntarlo primero y después distinguir la causa
                ' dejaría las dos cosas leyéndose como la misma.
                If TypeOf root.Children(c).Def Is WbPassthroughDef Then Continue For
                Dim idx = MemberIndexOf(def, root.Children(c))
                If idx < 0 Then
                    Throw New InvalidOperationException(
                        $"InsertarEnPosicionDeclarada({If(nodo.Signature, nodo.Def?.Name)}): no puedo ubicar " &
                        $"el subrecord '{root.Children(c).Signature}' en los miembros de {def.Signature}; " &
                        "insertar a ciegas corrompería el record.")
                End If
                If idx > memberIdx Then
                    insertAt = c
                    Exit For
                End If
            Next
            root.InsertarHijo(insertAt, nodo)
            Return nodo
        End Function

        ''' <summary>Índice del miembro del record al que corresponde un hijo de la raíz, o -1.
        ''' <para>Tiene que mirar DENTRO de las uniones de subrecords: al parsear una unión, el nodo
        ''' que queda es el del MIEMBRO elegido (el subrecord BOD2 o el BODT, por ejemplo) y no un
        ''' nodo de la unión, así que compararlo contra el miembro de nivel superior nunca
        ''' acierta.</para>
        ''' <para>Tratar "no lo identifiqué" como "va último" rompe el record: en un ARMO de Skyrim
        ''' sin DESC, el DESC terminaba en la posición 2 (<c>EDID DESC BODT RNAM DATA DNAM</c> en
        ''' vez de <c>EDID BODT RNAM DESC DATA DNAM</c>), y al releer esa salida se descartaban
        ''' BODT, RNAM, DATA y DNAM por venir fuera de orden — una armadura sin body template, sin
        ''' raza, sin valor ni peso y sin armor rating.</para></summary>
        Private Function MemberIndexOf(def As WbRecordDef, child As WbNode) As Integer
            For i = 0 To def.Members.Length - 1
                If def.Members(i) Is child.Def Then Return i
                Dim u = TryCast(def.Members(i), WbRUnionDef)
                If u IsNot Nothing Then
                    For Each um In u.Members
                        If um Is child.Def Then Return i
                    Next
                End If
            Next
            Return -1
        End Function


        ''' <summary>Agrega un elemento vacío al final de un arreglo y lo devuelve.
        '''
        ''' <para>El elemento se arma con la misma declaración que usa la lectura, así que sale con
        ''' la forma que el formato le da: los campos obligatorios presentes y los opcionales no.
        ''' Escribirle encima es lo mismo que escribirle a uno leído.</para>
        '''
        ''' <para>Devuelve Nothing si el nodo no es un arreglo. No inventa uno: agregar un elemento
        ''' a algo que no es una lista es un error de quien llama, no algo que convenga tolerar.</para></summary>
        Public Function AgregarElemento(contenedor As WbNode, ctx As WbContext) As WbNode
            If contenedor Is Nothing Then Return Nothing

            Dim porMiembro = TryCast(contenedor.Def, WbRArrayDef)
            If porMiembro IsNot Nothing Then
                AsegurarContador(contenedor, ctx, porMiembro.CountPath)
                Dim nuevo = porMiembro.Element.CreateRequired(ctx)
                nuevo.Parent = contenedor
                contenedor.AddChild(nuevo)
                Return nuevo
            End If

            Dim porValor = TryCast(contenedor.Def, WbArrayDef)
            If porValor IsNot Nothing Then
                AsegurarContador(contenedor, ctx, porValor.CountPath)
                Dim nuevo = porValor.Element.CreateDefault(ctx)
                nuevo.Parent = contenedor
                contenedor.AddChild(nuevo)
                Return nuevo
            End If

            Return Nothing
        End Function

        ''' <summary>Saca del record el campo que esta en esa ruta, dejandolo AUSENTE.
        ''' <para>Ausente no es lo mismo que valer cero: el formato distingue las dos cosas y hay
        ''' campos donde el motor se comporta distinto segun el subrecord este o no.</para>
        ''' <para>Devuelve False si la ruta no resuelve: no habia nada que sacar.</para></summary>
        Public Function QuitarCampo(nodo As WbNode, ruta As String) As Boolean
            If nodo Is Nothing OrElse String.IsNullOrEmpty(ruta) Then Return False
            Dim destino = nodo.ByFieldPath(ruta)
            If destino Is Nothing Then Return False
            ' Se sube hasta el SUBRECORD que contiene al campo: sacar una hoja de adentro de una
            ' estructura dejaria el subrecord con menos bytes de los que su declaracion espera, y la
            ' relectura descartaria todo lo que viniera despues. El que se va es el subrecord entero.
            Dim actual = destino
            While actual IsNot Nothing
                If TypeOf actual.Def Is WbSubrecordDef AndAlso actual.Parent IsNot Nothing Then
                    ' Una sola implementacion de "sacar": la misma que usa QuitarSubrecord.
                    Return RemoveSubrecord(actual.Parent, actual.Signature) > 0
                End If
                actual = actual.Parent
            End While
            Return False
        End Function

        ''' <summary>⛔⛔ RECORTA LA COLA OPCIONAL de una estructura de VALORES, dejándola en su prefijo
        ''' obligatorio. Un <c>OptionalFrom(N)</c> se serializa como PREFIJO: los miembros 0..N-1 están siempre y
        ''' los de N en adelante están o no están, pero nunca con un hueco en el medio.
        ''' <para>⛔⛔ HOY ESTO ES UNA OPERACIÓN DE IDA, y hay que saberlo antes de usarla: el escritor NO tiene
        ''' forma de volver a hacer crecer un <c>Struct</c> recortado — <see cref="MiembrosDe"/> sabe crecer un
        ''' <c>RStruct</c> pero no un <c>Struct</c>, así que un `Escribir` sobre un miembro que se fue es un
        ''' no-op MUDO. Acá hubo un dual (`AsegurarPrefijoDeStruct`) y se sacó: no tenía un solo llamador, no lo
        ''' corría ningún gate, y su retorno confundía "ya estaba completo" con "no se pudo". Publicar en una
        ''' librería que enlazan dos aplicaciones un primitivo que nunca corrió es peor que declarar la asimetría.
        ''' El día que alguien necesite crecer, que lo escriba CON su llamador y su testigo.</para>
        ''' <para>⛔ POR QUÉ NO SIRVE <see cref="QuitarCampo"/> PARA ESTO: esa sube hasta el SUBRECORD y se lleva
        ''' el subrecord entero. Pedirle "que no esté el último miembro" borraba el `TEND` completo y la capa se
        ''' quedaba sin intensidad ni color. MEDIDO con sonda sobre esta misma librería.</para>
        ''' <para>⛔ ES OPT-IN, y por eso está acá y no en <c>WbStructDef.CreateDefault</c>. Crear los structs
        ''' truncados POR DEFECTO cambiaría la regla de nacimiento de los 170 <c>OptionalFrom</c> del esquema
        ''' (FO4 + SSE) y rompería en silencio a todo el que escriba un miembro opcional de un struct recién
        ''' creado — hoy `Escribir` NO puede crearlo: <see cref="MiembrosDe"/> sólo sabe crecer `RStruct`, no
        ''' `Struct`. Y además xEdit tampoco trunca al CREAR (<c>StructDoInit</c> crea todos los miembros cuando
        ''' no hay datos de origen); donde sí aplica <c>OptionalFromElement</c> es al COPIAR (<c>Assign</c>), o
        ''' sea "el destino hereda el largo de la fuente". Quien quiera esa ley la pide acá, explícito.</para>
        ''' <para>Devuelve True si sacó algo. No hace nada si el nodo no es un struct con cola opcional.
        ''' <b>Tampoco hace nada con `OptionalFrom(0)`</b>, que SÍ es un struct con cola opcional: ahí el prefijo
        ''' obligatorio serían CERO miembros y el subrecord saldría con el cuerpo vacío, así que devuelve False.
        ''' Es decir que el False mezcla TRES cosas: «no correspondía», «me negué» y «ya estaba recortado»
        ''' --el `quitados = 0` de un nodo que ya viene con su prefijo, que es el caso MÁS frecuente del corpus
        ''' (en Skyrim no hay una sola capa recortable y en FO4 dejan de haberla apenas se guarda una vez)--.
        ''' Es la misma confusión por la que se descartó `AsegurarPrefijoDeStruct`; acá se deja a propósito, porque
        ''' distinguirlos costaría cambiar la firma de una función `Public` de una librería que enlazan dos
        ''' aplicaciones, y el único llamador de hoy descarta el retorno: la diferencia en el resultado es cero.</para></summary>
        Public Function RecortarColaOpcional(nodo As WbNode) As Boolean
            If nodo Is Nothing Then Return False
            Dim sd = TryCast(nodo.Def, WbStructDef)
            If sd Is Nothing OrElse sd.OptionalFromElement < 0 Then Return False
            ' ⛔ PISO EN 1 MIEMBRO. Con `OptionalFrom(0)` el bucle sacaría TODOS los hijos y el subrecord se
            ' emitiría con cuerpo de CERO bytes. El esquema declara cinco structs así --todos en Skyrim y todos
            ' `AsRequired`: CSGD, CSME, CSCR, CSFL y el DATA de EFSH--, así que no es hipotético: es el segundo
            ' dueño esperando. Hoy el único llamador es el `TEND`, que es `OptionalFrom(1)`, pero un primitivo
            ' público de una librería que enlazan dos aplicaciones no se apoya en quién lo llama hoy.
            If sd.OptionalFromElement < 1 Then Return False
            Dim quitados As Integer = 0
            While nodo.ChildCount > sd.OptionalFromElement
                nodo.QuitarHijoEn(nodo.ChildCount - 1)
                quitados += 1
            End While
            Return quitados > 0
        End Function

        ''' <summary>Quita un elemento de un arreglo. Devuelve False si el índice no existe.
        ''' <para>El contador del arreglo, si el formato lo declara aparte, se recalcula solo al
        ''' escribir: no hay que acordarse de bajarlo a mano.</para></summary>
        Public Function QuitarElemento(contenedor As WbNode, indice As Integer) As Boolean
            If contenedor Is Nothing OrElse indice < 0 OrElse indice >= contenedor.Children.Count Then Return False
            contenedor.QuitarHijoEn(indice)
            Return True
        End Function

''' <summary>Reordena los elementos de un arreglo segun una permutacion de sus posiciones
''' actuales: <c>permutacion(i)</c> es el elemento que queda en la posicion i.
''' <para>El orden de los elementos ES un dato del record —el formato lo conserva tal cual y hay
''' arreglos donde la posicion misma significa algo—, asi que moverlos tiene que ser una
''' operacion del motor y no algo que cada consumidor arme sacando y volviendo a poner: eso
''' obligaria a copiar los campos de cada elemento a mano.</para>
''' <para>Exige una permutacion COMPLETA. Una lista parcial o con repetidos no reordena a medias:
''' devuelve False y no toca nada, porque un reorden silenciosamente incompleto deja el record
''' en un estado que nadie pidio.</para></summary>
        Public Function ReordenarElementos(contenedor As WbNode, permutacion As IList(Of Integer)) As Boolean
            If contenedor Is Nothing OrElse permutacion Is Nothing Then Return False
            Dim n = contenedor.Children.Count
            If permutacion.Count <> n Then Return False
            Dim visto(If(n = 0, 0, n - 1)) As Boolean
            For Each i In permutacion
                If i < 0 OrElse i >= n OrElse visto(i) Then Return False
                visto(i) = True
            Next
            Dim ordenados As New List(Of WbNode)(n)
            For Each i In permutacion
                ordenados.Add(contenedor.Children(i))
            Next
            contenedor.LimpiarHijos()
            For Each hijo In ordenados
                contenedor.AddChild(hijo)
            Next
            Return True
        End Function

    End Module

End Namespace
