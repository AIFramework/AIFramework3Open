# Журнал изменений

Здесь записаны изменения, после которых тот же вызов даёт другой результат: исправленная
формула, другое значение по умолчанию, отказ там, где раньше был ответ. Новые функции без
изменения старых сюда не попадают. Свежие записи сверху.

## 2026-12-21 — версия 4.3.0: записка MAS (ответ по схеме, коды отказа, точная цепочка, показное имя модели)

### Версия пакетов

| Пакеты | Было | Стало |
|---|---|---|
| все обычные пакеты AIF (`Directory.Build.props`) | 4.2.0 | 4.3.0 |
| `AI.Agents.Contracts`, `AI.Agents.Interop` (предварительные) | 0.3.0-preview.1 | 0.4.0-preview.1 |

Минорная версия: публичный API только добавлен (`ResponseSchema`, `JsonCandidates`, `SchemaCall`, `ModelMatrix.ChainFor` → `ChainRow`, `ShownModel`, `LlmFailureTexts`, `CallRecord`, новые значения `LlmFailure` и `MatrixIssueKind`), прежнее помечено `[Obsolete]` с адаптером (`LlmAnswers.RequireJson`, `CellAdmission.Roles`/`TaskKinds`/`Admits`), удалений нет. Interop требует точную версию `AI.LLM` — `[4.3.0]`. В версию вошли записи этого дня ниже: работы 1–4 записки MAS. Пакеты на nuget.org не выкладывались.

### Что изменится в MAS

Свои копии MAS заменяются функциями AIF; было → стало в одну строку.

| Место MAS | Было | Стало |
|---|---|---|
| `LlmJson` (`StripCodeFences`, `ExtractJson`, `ExtractObject`; 11 файлов) | свой извлекатель JSON из ответа | `JsonCandidates.Extract(text)` (кандидаты по порядку; выбирает проверка схемы) |
| `LlmJson.CompleteItems` | достройка оборванного массива на глаз | удаляется: обрыв по длине — `LlmStatus.Truncated` без значения и без повтора; оборванный шаг ReAct — отказ формата |
| повтор в `OpenRouterLlmClient` (не JSON → исключить ячейку, спросить следующую) | свой автомат на ячейку | `SchemaCall.AskAsync(cellPort, ask, cell.SchemaDelivery)` на ячейку; `SchemaViolation` — следующая ячейка (`ModelFallback.Cures` = да), выключения ячейки нет |
| `DecisionSchema.Read<T>` (разбор, 12 мест) | свой разбор и проверка | `SchemaCall.AskAsync(…)` дает проверенный `Text`, дальше `JsonSerializer.Deserialize<T>(answer.Text)` |
| `ProviderBook.ChainFor` (`Admits(role, kind)` по ячейкам) | свой обход цепочки и допуска | `book.Matrix.ChainFor(role, mode, kind)`: `.Refusal` — отказ без вызова, иначе `.Cells` — ячейки, уже допущенные в режиме |
| книга `models.json`: `admission.taskKinds` у ячеек | сужение ячейки по виду | `taskKinds` раздела + точные строки `taskChains`; перевод с тем же выбором посчитан скриптом по книге (в отчете сессии). Виды, которые MAS передает, но в `taskKinds` нет, станут отказом `UndeclaredTaskKind` — объявите их |
| публичное имя модели (свое поле и подмена id в тексте) | MAS прятал настоящий id сам | `publicName`/`publicId` у модели книги; `LlmAnswer.Shown`, `ModelMatrix.ShownOf(id)`; текст для человека — `answer.FailureText` как есть |
| показ текста сбоя пользователю | `FailureText` (сырой текст провайдера, с настоящими id) | `FailureText` — фраза кода и публичное имя; сырой — `FailureDetail` (в журнал, не в показ); у исключения `AsLlmClient` — `Data[ModelTranslation.DetailKey]` |
| своя запись итога вызова (учет, разбор) | собирал из нескольких мест | `IRoutingJournal.WriteAsync(CallRecord)`: одна запись на каждый итог, в том числе отказ без вызова; `Shown` — показное, `Service` — ячейка, имя у провайдера, сырой текст, попытки по ячейкам с итогом схемы |

### Публичное имя модели и одна запись итога вызова (записка MAS, работа 3)

Задача: человек видит модель и сбой, не видя настоящих id; учет видит все. Инвариант: на границе маршрутизатора `FailureText` = фраза кода (`LlmFailureTexts.For`) и публичное имя ячейки, сырой текст — только `FailureDetail` и запись итога. Книга без новых полей: показное имя — id модели книги, выбор ячеек прежний (эталон `ChainChoiceSnapshotTests` совпал).

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `LlmAnswer.FailureText` во всех портах AIF (перевод ответа и исключения клиента, сторож потока, маршрутизатор, автомат схемы, `RequireJson`) | сырой текст: `429 …`, «ответила модель alpha/x», «Режима «v» нет…» | фраза кода; у маршрутизатора — «Модель {publicName}: …», у отказа без вызова — фраза без модели | `ShownModelTests`, храповик `raw-failure-text` (было 5 файлов, порог 0) |
| сырой текст | в `FailureText` | `LlmAnswer.FailureDetail`; у чужого порта, который пишет сырой текст в `FailureText`, маршрутизатор переносит его в `FailureDetail` | `ChainExhausted_ShownTextHasPublicNameOnly_DetailKeepsRaw`, `Substitution_ProviderModelOnlyInDetail` |
| исключение `AsLlmClient` | текст исключения нес сырой текст провайдера | текст исключения — показной; сырой — `Exception.Data[ModelTranslation.DetailKey]`, `ToAnswer` возвращает его в `FailureDetail` | `OldClient_ExceptionMessageHasNoRealIds_DetailInData` |
| книга: `publicName`, `publicId` у модели | неизвестное поле — ошибка | необязательные; пустая строка — ошибка загрузки | `BookWithoutPublicFields_ShownIsModelId`, `EmptyPublicField_IsLoadError` |
| запись итога | только решения порядка (`RoutingDecision`) | `CallRecord` на каждый итог (успех, сбой, отказ без вызова); `Service.Attempts` — каждая ячейка со своим `Structured` (В4) | `Record_WrittenOnSuccess…`, `Record_WrittenOnRefusal…`, `Record_SchemaViolation_ShowsEveryCell` |

Новое добавлением: `ShownModel`, `LlmFailureTexts.For`, `LlmAnswer.FailureDetail` и `Shown`, `ModelCell.Shown`, `ModelMatrix.ShownOf`, `CallRecord`, `CallShown`, `CallService`, `CallAttempt`, `ModelTranslation.DetailKey`; `IRoutingJournal.WriteAsync(CallRecord)` — метод с телом по умолчанию (журнал, написанный до 4.3, собирается и итоги не получает). Пример: `ModelMatrixDemo` → «публичное имя модели и запись итога».

Что изменится в MAS: кто показывает `FailureText` пользователю — увидит фразу и публичное имя вместо текста провайдера; кто разбирал `FailureText` (или текст исключения `AsLlmClient`) ради подробностей — читать `FailureDetail` (или `Data[DetailKey]`). Решения по тексту не принимаются и прежде: код в `Failure`.

### Точная цепочка по виду задачи (записка MAS, работа 1)

Задача: (роль, режим, вид или ничего) → одна цепочка моделей. Инвариант: у ключа «роль × режим × вид | без вида» одна строка, выбирает ее одна функция — точная, иначе общая. Книга без новых полей ведет себя как прежде: снимок выбора ячеек (роли × режимы × {без вида, виды из `admission`, незнакомый}) снят до правки отдельным коммитом и совпал после (`ChainChoiceSnapshotTests`).

| Место | Было | Стало | Эталон |
|---|---|---|---|
| выбор строки | цепочку (`ChainOf`) и допуск ячеек (`Admits`) порт складывал сам, продукт — своим обходом | `ModelMatrix.ChainFor(role, mode, taskKind)` → `ChainRow`: точная строка `taskChains`, иначе общая; ячейки уже допущены в режиме (включены, провайдер допущен). `MatrixModelPort` берет строку этой же функцией один раз и из точной в общую не переходит | `TaskChainTests` |
| вид не объявлен (книга с `taskKinds`) | — (раздела не было) | `LlmFailure.UndeclaredTaskKind`, модель не вызывается; `AsLlmClient` — `NotRetryable`; `ModelFallback.Cures` — нет | `UndeclaredKind_RefusedByCode_NoModelCall` |
| вид объявлен, точной строки нет; книга без `taskKinds` | — | общая строка | `ChainFor_DeclaredKindWithoutExactRow_TakesGeneralRow`, `BookWithoutTaskKinds_AnyKind_TakesGeneralRow` |
| контур | внешние ячейки отсекал порт | `ChainFor` их не отдает: внешний провайдер в данных книги в строку режима без выхода наружу не попадает | `Contour_ExternalProviderInData_NotReturned` |
| повтор ключа JSON в `chains`/`taskChains`, вида в `taskKinds` | молча бралось последнее значение | ошибка загрузки `DuplicateKey` (В8) | `Load_DuplicateJsonKey_IsError` |
| ошибки книги | — | `UndeclaredTaskKind`, `ExactWithoutGeneral`, `EmptyExactChain`, `ExactWithCellTaskKinds` (точные строки и `admission.taskKinds` в одной книге), `UnknownMode` и `UnknownModel` в точной строке — с путем и причиной | `Load_BrokenTaskChains_ErrorWithReason` |
| `admission.roles`, `admission.taskKinds` | условие допуска | работают до 5.0, при загрузке — предупреждение `Deprecated`; `CellAdmission.Roles`, `TaskKinds`, `Admits` — `[Obsolete]`-адаптер над внутренними полями (AIF их не зовет: храповик устаревшего — 0) | `Load_OldCellNarrowing_WorksWithDeprecatedWarning` |
| `ModelPort.Routed(chains)` (старые цепочки) | писал ячейке `admission.roles` своей роли | не пишет: id модели и так свой у роли | эталон выбора и тесты старых цепочек |
| журнал и итог | — | `RoutingDecision.ChainTaskKind`, `RoutingOutcome.ChainTaskKind`: какая строка взята (`null` — общая) | `ChosenRow_InJournalAndOutcome` |

Новое добавлением: `ModelMatrix.ChainFor`, `ModelMatrix.TaskKinds`, `ChainRow`, `LlmFailure.UndeclaredTaskKind`, `MatrixIssueKind` (`UndeclaredTaskKind`, `DuplicateKey`, `ExactWithoutGeneral`, `EmptyExactChain`, `ExactWithCellTaskKinds`, `Deprecated`). `CellAdmission.Roles` и `TaskKinds` больше не `required` (не заданы — пусто): создание и чтение прежние. Чтение цепочек вынесено из `MatrixReader` в свой класс `MatrixChainReader`; `MatrixReader` — 445 строк вместо 525 (правило 500 строк на объект). Пример: `ModelMatrixDemo` → «точная цепочка по виду задачи».

### Код отказа доходит до вызывающего на любом входе (записка MAS, работа 4)

Пустая цепочка «роль × режим» (`RoleUnavailable`) и неизвестный режим (`UnknownMode`) на пути порта и прежде давали свой код. Дефект был на переводе в старую форму: запасная ветка «прочее → 500» делала из них повторяемый сбой сервера, а обратный перевод — `Other`.

| Вход | Было | Стало | Эталон |
|---|---|---|---|
| `port.AsLlmClient(role)`, все четыре `Send*` | `LlmRequestException` 500, `IsRetryable = true`; `RetryPolicy` повторял; код только в тексте | `LlmRequestException.NotRetryable` (без кода HTTP, `IsRetryable = false`, `Classify` → `Fatal`), код в `Exception.Data["LlmFailure"]`; одна попытка | `RefusalCodeTests.AsLlmClient_EverySend_SameCode_NotRetryable` |
| движки `react` и `plan` (`EngineModels` → `AsLlmClient`) | `Failed/ModelFailure`, в `Unfinished` — `Other: …` | `RoleUnavailable: …` | `Engines_ReportTheCode_NotOther` |
| порт над `AsLlmClient` | `Failed/Other`; `ModelFallback.Cures(Other)` — переход к следующей модели | `Failed/RoleUnavailable`, перехода нет | `PortOverAsLlmClient_SameCode_NoFallback` |
| перевод «итог → исключение → итог» | `Cancelled`, `Stalled` → `Network`; `InvalidOutput`, `UnknownMode`, `RoleUnavailable`, `SchemaViolation` → `Other` | каждый заданный код возвращается собой (`ModelTranslation.FailureKey` в `Exception.Data`); незаданный — `Other`, как было. Следствие: порт над `AsLlmClient` при `Cancelled` больше не переходит к следующей модели (`Cures(Cancelled)` — нет, как у прямого порта) | `EveryFailure_SurvivesExceptionRoundTrip` |
| `ModelTranslation.ToException` | `switch` с запасной веткой 500 | таблица `FailureRows`: код → исключение; кода нет в таблице — `ArgumentOutOfRangeException` (новый код = новая строка); `UnknownMode`, `RoleUnavailable`, `SchemaViolation` — «без HTTP, не повторять» | тот же круговой тест по всем значениям `LlmFailure` |

Порт, поток и сторож (`Watched`) отдавали код и раньше — это закреплено тем же тестом (`Port_Stream_Watched_SameCode_NoModelCall`). Ноль вызовов модели — на всех входах. Новое добавлением: `LlmRequestException.NotRetryable(string)` (AI.LLM), `ModelTranslation.FailureKey`.

Что изменится в MAS: свой обход цепочек MAS этим не задет. Если MAS зовет движки AIF или `AsLlmClient` над `ModelPort.Routed` — вместо `Other` придет `RoleUnavailable`/`UnknownMode`, и повтора не будет.

### Ответ модели по схеме: одна проверка, один извлекатель, один автомат (записка MAS, работа 2)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| ответ по схеме (`ModelAsk.Schema`) у порта над клиентом | `Ok`, если текст разбирается как JSON (схема не сверялась); иначе `Failed`, `InvalidOutput` | `SchemaCall`: проверка по схеме (`ResponseSchema`), один повтор с замечанием «поле $.x: ожидалось …, пришло …», затем `Failed`, `SchemaViolation` с перечнем в `LlmAnswer.Structured.Issues`; `Ok` — `Text` ровно JSON проверенного значения; расход по обеим попыткам | `SchemaAnswer_NotJson_RetriedOnce_ThenSchemaViolation_WithUsageOfBoth`, `SchemaCallTests` |
| ответ по схеме через матрицу (`ModelPort.Routed`) | проверял порт ячейки (JSON ли); не JSON — `InvalidOutput`, следующая ячейка, сбой ячейки `Unavailable` (шел в счет выключения) | `SchemaCall` на каждую ячейку со способом ячейки; на ячейку не больше двух вызовов; `SchemaViolation` — следующая ячейка без выключения; цепочка кончилась — `SchemaViolation` с перечнем последней ячейки | `MatrixSchemaTests` (первая дважды неверна → вторая верна; все неверны; цепочка из одной ячейки; 5 нарушений подряд — ячейка доступна) |
| поток с схемой | кадры текста, затем итог | один итоговый кадр после проверки: неверный кусок не показывается | `Stream_WithSchema_OneFinalFrame_CheckedValue` |
| способ выдачи | только `response_format: json_schema` | поле ячейки книги `schemaDelivery`: `native_schema` (нет поля — оно же, как было), `tool_call`, `text`; незнакомое значение — ошибка загрузки | `CellDelivery_FromTheBook_ToolCall_And_NoFieldIsNative`, `UnknownDelivery_InTheBook_IsLoadError` |
| провайдер отверг схему в родном режиме | `ProviderRefusal` | так же, без тихого перехода на другой способ: меняйте `schemaDelivery` ячейки в книге | `ProviderRejectsNativeSchema_IsItsRefusal_NoOtherDelivery` |
| обрыв по длине при схеме | `Truncated` с куском JSON в `Text` | `Truncated`, `Text = null`, повтора нет | `TruncatedOrEmpty_NoRetry_NoValue` |
| имя схемы у провайдера | всегда `response` | `ModelAsk.SchemaName`, нет — `response`; перевод обратно сохраняет имя | `ModelTranslationTable` |
| `ReActJsonParser.TryParseObject` (шаг ReAct `StructuredJsonPolicy`) | оборванный по лимиту объект достраивался (`RepairTruncatedObject`): закрывалась строка и скобки, обрубок значения шел в аргумент инструмента | `null` → шаг `IsMalformed` (отказ формата); `RepairTruncatedObject` — `[Obsolete]`, удаляется в 5.0 (решение В3) | `StructuredJsonPolicy_Parse_TruncatedJson_IsMalformed_NotRepaired` (3 входа, прежде — 3 теста на достройку) |
| `LlmAnswers.RequireJson` | правило ответа по схеме | `[Obsolete]`, поведение прежнее, удаляется в 5.0 | `RequireJson_LeavesNonOkAnswersAlone` |
| `LlmFailure.InvalidOutput` | выдавался портом над клиентом | порты AIF с 4.3 не выдают; значение остается (В11) | — |

Новое (добавлением, Contracts): `ResponseSchema` (`Load`, `Check`, `DefaultMaxDepth`), `SchemaIssue`, `SchemaDelivery`, `StructuredOutcome`, `JsonCandidates` (`Extract`, `StripWrapping`), `SchemaCall` (`AskAsync`, `ToolName`), `LlmFailure.SchemaViolation`, `ModelAsk.SchemaName`, `ModelAsk.Delivery`, `LlmAnswer.Structured`, `ModelCell.SchemaDelivery`.

Подмножество схемы — договор с MAS: `type` (одна строка, `integer` тоже), `required`, `properties`, `additionalProperties`, `items`, `enum`, `const`, `oneOf`, `anyOf`, `minItems`, `maxItems`, `minLength`, `maxLength`, `minimum`, `maximum`, `$ref` на `#/$defs/…` (рекурсия разрешена). Прочие слова (`pattern`, `format`, `if/then/else`, `allOf`, `not`, `patternProperties`, `uniqueItems`, `default`, массив типов) — ошибка загрузки, а не пропуск. Предел вложенности значения — параметр `maxDepth` (32), глубже — нарушение `depth`. Длина строки — в символах Юникода (как у jsonschema), `integer` принимает `1.0`.

Сверка с Python jsonschema 4.26 (draft 2020-12) — `Tests/unit/AI.Agents.Contracts.Tests/SchemaCases`: схемы А, Б, В главного чата (синтетика), 20 входов; вердикт совпадает на всех, названные нарушения (путь и слово) находят обе проверки. Предел глубины есть только у AIF: на этом входе jsonschema говорит «верно». Вердикты пересобираются `py SchemaCases/check_jsonschema.py`. Извлекатель — на обертках ` ```json `, ` ``` `, `<think>…</think>`, текст до и после, `}` внутри строки (`JsonCandidatesTests`).

Храповик `LlmOneHomeRatchetTests`: дома — `JsonCandidates` (извлекатели и ограды), `ResponseSchema` (проверка схемы). Пороги прежние: извлекателей 6, оград 3, проверок 0. Порт без матрицы перешел на дом; `RequireJson` остается адаптером до 5.0; четыре копии в `AI.LLM` и `AI.Script.Llm` — до Ш8: стабильные пакеты не ссылаются на предварительный Contracts (В2 «в»).

## 2026-12-17 — версия 4.2.0

### Версия пакетов

| Пакеты | Было | Стало |
|---|---|---|
| все обычные пакеты AIF (`Directory.Build.props`) | 4.1.0 | 4.2.0 |
| `AI.Agents.Contracts`, `AI.Agents.Interop` (предварительные) | 0.2.0-preview.1 | 0.3.0-preview.1 |

Минорная версия: публичный API только добавлен (`GenerateSettings.With`, `GenerateSettings.Unset`, `ChatLLMApi : ILLMClient`, `ModelPort.Fixed(ChatLLMApi, …)`, `ModelTranslation.ToChunks`/`ToStreamChunk`/`ToMessageRole`, `HttpStatusTable.StatusOf`/`StatusOfFinish`), прежнее помечено `[Obsolete]` с адаптером, удалений нет. Interop требует точную версию `AI.LLM` — `[4.2.0]`. В версию вошли записи этого дня ниже: хвосты № 195 и № 196, Ш2 (Р-1, Р-9, AsLlmClient). Пакеты на nuget.org не выкладывались.

### Формы обмена с моделью: входы AI.LLM — устаревшие адаптеры, канон в Contracts (Р-1 (а), Ш2, реестр № 193)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi` | клиент провода; агентам и порту нужен был `LLMBase` поверх него | реализует `ILLMClient` (явно, добавлением): `WithLLM(api)`, `api.AsModelPort(…)`, `ModelPort.Fixed(api, capabilities)` без прослойки; тело запроса то же | `PortEntryBodyTests` (вход «ChatLLMApi как ILLMClient», «контракт над ChatLLMApi»), `Client_SendFullAsync_PassesStreamChunksWhileCollectingAnswer` (ChatLLMApi и LLMBase) |
| `LLMBase`, `LLMOptions`, `LLMWithOpenRouterClient`, `LLMWithVLLMClient`, `WithLLM(LLMBase)` у трёх построителей | обычные публичные типы | `[Obsolete]` (CS0618), поведение прежнее; сообщение называет форму контракта (`IModelPort`, `ModelAsk`) и переход (`ModelPort.Fixed`, `ModelTranslation.ToSettings`) | `ObsoleteFormsTests` (каждое сообщение называет существующие тип Contracts и метод перевода) |
| `Roles`, `LLMMessage.CreateMessage(Roles, …)` | перечисление ролей AI.LLM | `[Obsolete]`: роль контракта — `MessageRole`, перевод `ModelTranslation.ToMessageRole`; внутри библиотеки вызовы заменены на `new LLMMessage("user", …)` (то же значение роли) | `Role_TranslatesToContractRole`, `EveryRole_Translates` |
| `UsageCost` | не используется | `[Obsolete]`: стоимость — `ModelUsage.Cost` | `ObsoleteFormsTests` |
| перевод кадра потока | дважды вписан на месте: `ClientModelPort` (кадр провода → кадры контракта) и `PortLlmClient` (обратно) | один перевод в `ModelTranslation`: `ToChunks(LLMStreamChunk)` и `ToStreamChunk(LlmChunk)` | `StreamChunk_TranslatesToContractChunks` (5 случаев), `ContractChunk_TranslatesBack` |
| Атлас: `DupJudge`, `LlmSelector` | клиент `LLMWithOpenRouterClient` с `LLMOptions { Temperature = 0 }` | `OpenRouterModelApi` и `GenerateSettings.With(temperature: 0)` в запросе; тело то же | Atlas.UnitTests |

Проводные DTO `LLMMessage`, `ChatCompletionsResponse`, `Usage`, `LLMStreamChunk`, `SendDataLLM`, `GenerateSettings` не помечены: ими пользуется сам `ChatLLMApi`, и пометка дала бы 585 обращений при храповике устаревшего API 0. Форма контракта и перевод для каждого — в `ModelTranslation` (`ToModelMessage`/`ToLlmMessage`, `ToAnswer`/`ToResponse`, `ToUsage`/`ToLlmUsage`, `ToChunks`/`ToStreamChunk`, `ToSettings`). Храповик форм обмена (`ExchangeFormsRatchetTests`): роль 4 → 3, настройки 5 → 4, расход 11 → 10; сообщение 3, кадр 3, ответ 2 — без изменений.

Как перейти (одна строка): `new LLMBase(api)` → `api` (как `ILLMClient`) или `ModelPort.Fixed(api, capabilities)`; `new LLMWithOpenRouterClient(new LLMOptions { ApiKey = k, ModelName = m })` → `new OpenRouterModelApi(k, m, prompt: null)`; `LLMOptions.Temperature` → `GenerateSettings.With(temperature: …)` в запросе или `ModelAsk.Temperature`; `LLMMessage.CreateMessage(Roles.User, t)` → `new LLMMessage("user", t)`.

Что изменится в MAS: поведение — ничего; при сборке — CS0618 на `LLMBase`, `LLMOptions`, `Roles`, `LLMWithOpenRouterClient`. Что изменится в «Коконе» (`TreatWarningsAsErrors`): `new LLMBase(api)` станет ошибкой сборки при сдвиге закрепа — замена `api` или `ModelPort.Fixed(api, capabilities)`. FAIRouter: `OpenAiCompatibleLlm : LLMBase` получит CS0618 (предупреждение).

### GenerateSettings: конструктор с умолчаниями устарел, создание — с явным выбором (Р-9, реестр № 193)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `new GenerateSettings()`, `new GenerateSettings(temperature: …, maxTokens: …)`, `new GenerateSettings { … }` | молча заполняли `temperature 0.1`, `repetition_penalty 1.05`, `top_p 0.95`, `top_k 20`, `min_tokens 8`, `max_tokens 3012` | значения те же, тело запроса то же байт в байт; конструктор помечен `[Obsolete]` (CS0618), сообщение называет переход | `GenerateSettingsDefaultsTests.FormerConstructor_SendsFormerBody_ByteForByte` (эталон снят с провода до правки) |
| новый `new GenerateSettings(GenerateSettings.Unset) { … }` | — | явный выбор «ничего не задано», инициализатор задаёт нужное; уходит только заданное | `Unset_WithInitializer_SendsOnlyInitialized`, `NothingSet_SendsNoGenerationFields` |
| новый `GenerateSettings.With(temperature:, topP:, topK:, repetitionPenalty:, minTokens:, maxTokens:, reasoningEffort:)` | — | задано только названное, прочее `null` и на провод не уходит; без аргументов — как `ProviderDefaults()` | `With_SendsOnlyWhatIsSet` (6 полей поодиночке), `NothingSet_SendsNoGenerationFields` |

Было → стало в теле запроса:

```
new GenerateSettings()            {"model":…,"messages":[…],"temperature":0.1,"repetition_penalty":1.05,"top_p":0.95,"top_k":20,"min_tokens":8,"max_tokens":3012,"stream":true}
GenerateSettings.ProviderDefaults() {"model":…,"messages":[…],"stream":true}
GenerateSettings.With(maxTokens: 700) {"model":…,"messages":[…],"max_tokens":700,"stream":true}
```

Как перейти: `new GenerateSettings { MaxTokens = 512 }` → `new GenerateSettings(GenerateSettings.Unset) { MaxTokens = 512 }` или `GenerateSettings.With(maxTokens: 512)`; `new GenerateSettings()` ради «ничего не задано» → `GenerateSettings.ProviderDefaults()`. Кто действительно хочет прежние значения, задаёт их явно: `GenerateSettings.With(temperature: 0.1, topP: 0.95, topK: 20, repetitionPenalty: 1.05, minTokens: 8, maxTokens: 3012)`.

Что изменится в MAS: поведение — ничего; при сборке — предупреждение CS0618 на каждом `new GenerateSettings`. Что изменится в «Коконе» (`TreatWarningsAsErrors`): `ModelSetup.cs:65` `new GenerateSettings { IncludeUsage = true }` станет ошибкой сборки при сдвиге закрепа — замена `new GenerateSettings(GenerateSettings.Unset) { IncludeUsage = true }`. Заодно уйдут `max_tokens 3012` и прочие умолчания, которые «Кокон» сейчас отправляет через начальные настройки порта.

Места самой библиотеки, что звали прежний конструктор (`Agent`, `PlanGenerator`, `LlmStepValidator`, `NativeToolCallPolicy`, `StructuredJsonPolicy`, `DelegateReActSynthesizer`, адаптер настроек Semantic Kernel), переведены на `With(…)` с прежними скрытыми значениями, названными явно (`topP: 0.95, topK: 20, minTokens: 8, repetitionPenalty: 1.05`): тело запроса то же байт в байт (`LibrarySites_KeepFormerBody_WithHiddenValuesNamed`). Убрать ли эти скрытые значения у агентов — отдельное решение владельца. `LlmReranker` и так задавал всё явно. Храповик устаревших обращений остаётся 0.

### Без настроек — ничего не задано: каждый вход в модель шлёт одно тело (AsLlmClient (а), Ш2)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi` с `generateSettings: null` (все `Send…`), `LLMBase` с `null`, `new SendDataLLM(model)` (в том числе тело `TokenizeAsync`) | `null` заменялся умолчаниями `GenerateSettings`: `temperature 0.1, repetition_penalty 1.05, top_p 0.95, top_k 20, min_tokens 8, max_tokens 3012` | `null` — `GenerateSettings.ProviderDefaults()`: ничего не задано, провайдер применяет свои умолчания | `PortEntryBodyTests.EveryEntryWithoutSettings_SendsOnlyModelAndMessages` (8 входов: путь контракта, начальные настройки порта, `AsLlmClient`, `LLMBase`, `ChatLLMApi`), `SendDataWithoutSettings_HasNoGenerationFields` |
| модуль `llm` скрипта (`llm.ask`, `llm.chat`, `llm.json`, `llm.classify`) и `ScriptWriter` | начинали с `new GenerateSettings()`: через `AsLlmClient` уходили `temperature 0.1` и `max_tokens 3012`, которых пользователь скрипта не задавал | начинают с `ProviderDefaults()`: уходят только `temperature` и `max_tokens`, заданные в скрипте | `LlmTests.Ask_SendsOnlyWhatScriptSet` (4 вызова), `ScriptToolTests.Writer_SendsNoUnsetGenerationFields` |
| `AsLlmClient` над матрицей | — (мост уже переводил только заданное) | закреплено тестом: мост и путь контракта шлют одно тело; незаданный предел ответа занимает предел ячейки при допуске (решение 2 этапа 1) и провайдеру не уходит | `PortEntryBodyTests.OverMatrix_BridgeAndContract_SendOneBody` |

Было → стало в теле запроса `api.SendWithContextAsync(messages)` без настроек:

```
было   {"model":"m","messages":[…],"temperature":0.1,"repetition_penalty":1.05,"top_p":0.95,"top_k":20,"min_tokens":8,"max_tokens":3012,"stream":true}
стало  {"model":"m","messages":[…],"stream":true}
```

Явный `new GenerateSettings()` по-прежнему шлёт прежние значения: `null` и «пустой конструктор» больше не одно и то же.

Что изменится в MAS: прямые вызовы `ChatLLMApi`/`LLMBase` без настроек (`settings` не передан или `null`) перестают ограничивать ответ 3012 токенами и задавать `temperature 0.1`, `top_k 20`, `top_p 0.95`, `min_tokens 8`, `repetition_penalty 1.05`: длину и стиль задаёт провайдер. Ответы могут стать длиннее и разнообразнее. Где MAS нужен прежний предел — задать его явно: `MaxTokens = 3012`, `Temperature = 0.1`.

Где MAS проверить вызовы `AsLlmClient`: сам мост поведение не меняет (уходит то, что задано в переданных настройках). Проверить места, где в мост передаются настройки из `new GenerateSettings(...)`: устаревший конструктор вносит `temperature 0.1` и `max_tokens 3012`, даже если задано другое поле, и мост их передаст (остальные поля — `top_k`, `top_p`, `min_tokens`, `repetition_penalty` — мост не передаёт и пишет об этом предупреждение). Такие места — на `GenerateSettings.ProviderDefaults()` с нужными полями или `null`. Агенты AIF над мостом (`Agent`, `PlanGenerator`, политики ReAct, приёмка шага) задают свои `temperature` и `max_tokens` явно и не меняются.

### Один перевод расхода в расход контракта (Ш2)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `PlanningEngineAdapter` (движок plan) | свой перевод `AgentUsage → ModelUsage` рядом с `ModelTranslation.ToUsage(Usage)` | новый `ModelTranslation.ToUsage(AgentUsage)`; оба перевода — одно место `ModelTranslation` | `UsageTranslationTests` (6 ответов: расход агента из ответа переводится как сам ответ, кэш и рассуждение не теряются); храповик `ExchangeFormsRatchetTests.UsageTranslations` 2 → 1 |

Что изменится в MAS: ничего, числа расхода прежние.

### Поток SSE: finish_reason «error» и «content_filter» — отказ поставщика, а не обрыв связи (хвост № 195)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi` (собранный ответ) | `finish_reason: "error"` или `"content_filter"` без поля `error` — `InvalidOperationException`, клиент заворачивал его в «нет ответа» (`LlmRequestException` без кода): повтор как при обрыве связи, порт — `Network` | `LlmRequestException` с кодом по новой таблице `HttpStatusTable.StatusOfFinish`: `error` — 502 (сбой за посредником, повтор), `content_filter` — 451 (отказ, без повтора) | `SseStreamTests.FinishReasonFailure_IsProviderFailureWithItsCode`, `FinishReasonFailure_IsRetriedOnlyWhenRetryCanHelp`, `OrdinaryFinishReason_IsNoFailure` |

Что изменится в MAS: ответ, остановленный фильтром содержимого, больше не повторяется и приходит в порт как `ProviderRefusal`, а не `Network`; сорвавшаяся генерация (`error`) повторяется, как прежде, но после последней попытки приходит как `Other` с кодом 502, а не `Network`.

### Поток SSE: ошибка, названная словом, получает свой код (хвост № 195)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `LlmRequestException.FromStreamFrame` | код брался только из числа в `error.code`; `"code":"rate_limit_exceeded"`, `"type":"overloaded_error"`, `"status":"RESOURCE_EXHAUSTED"`, `"code":"429"` — отказ без кода | слово или число строкой в `code`, `type`, `status` переводится по новой таблице `HttpStatusTable.StatusOf` (22 слова OpenAI, Anthropic, Google); число в `code` главнее слова; незнакомое слово — отказ без кода, как прежде | `SseStreamTests.ErrorNameInsideStream_HasStatusOfItsName` (29 случаев), `ModelFailureTests.ErrorInsideStream_HasFailureOfItsCode` |

Что изменится в MAS: ошибка в потоке со словом вместо числа доходит до порта своим видом сбоя, а не `Network`: `rate_limit_exceeded`, `rate_limit_error`, `RESOURCE_EXHAUSTED` — `RateLimit` и повтор; `invalid_request_error`, `not_found_error` — `ProviderRefusal` без повтора; `authentication_error`, `insufficient_quota` — `Access` без повтора; `overloaded_error`, `api_error`, `UNAVAILABLE` — `Other` с повтором. `insufficient_quota` OpenAI отдает с кодом 429, но здесь он 402: повтор кончившегося счета не лечит.

### Сроки запроса: один срок на попытку (L9, реестр № 196)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `OpenRouterEmbedder`, `OpenRouterReranker` | свойство `RequestTimeout` (5 мин) и свой срок клиента 7 мин: `RequestTimeout` дольше 7 мин не действовал | срок попытки — только `RequestTimeout` | `RetryRuleTests.OpenRouter_RequestTimeout_IsTheAttemptDeadline` |
| `BaseInfinityEmbedder`, `InfinityReranker`, `Qwen3VLLMReranker` | 5 мин у клиента на попытку и свои 5 мин на все попытки вместе: повтор после долгой попытки получал остаток | 5 мин у клиента на каждую попытку | храповик `own-deadlines` (было 6 файлов, стало 2) |
| `BaseLLMServerAPI` | 7 мин у клиента и свои 90 с поверх (действовали 90 с) | 90 с у клиента | то же |

Что изменится у потребителя: `RequestTimeout` эмбеддера и реранкера OpenRouter действует при любом значении; у Infinity и Qwen3 каждая попытка получает полные 5 мин (худший случай — `Retry.MaxAttempts` × 5 мин). Сроки `ChatLLMApi` (получение потока 80 с, чтение потока 18 мин, чтение ответа токенизации 60 с) — по одному на свою фазу и не менялись.

### Одна таблица кодов ответа (L8, реестр № 196)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `RetryPolicy.IsTransient`, `ApiKeyPool.FailureOf`, `ModelTranslation.FailureOf`, `LlmRequestException.FromResponse` | четыре своих правила по коду: повторимость, вина ключа, вид сбоя порта, текст для человека | все читают `HttpStatusTable` (новый `StatusRule`: смысл, временный ли, вина ключа, текст); решения по каждому коду прежние | `StatusTableTests.EveryConsumer_ReadsTheTable` (коды 100–599), `Rows_AreTheFormerDecisions` (17 строк); храповик `transient-status` расширен на switch по кодам |
| `LlmRequestException.IsRetryable` при `Retry-After` | срок сверялся с `RetryPolicy.Default.MaxRetryAfter` (60 с), даже у `ChatLLMApi` со своей политикой | новая перегрузка `FromResponse(…, RetryPolicy policy)`: `ChatLLMApi` сверяет со своим `Retry.MaxRetryAfter`; старая перегрузка — с политикой по умолчанию, как прежде | `StatusTableTests.RetryAfter_IsComparedWithCallersPolicy` (4 случая), `ChatLLMApi_PassesItsOwnPolicy` |

Что изменится в MAS: ничего при политике повторов по умолчанию; у клиента со своим `MaxRetryAfter` отказ 429 с долгим `Retry-After` в его пределе становится повторимым (`IsRetryable`).

### Эмбеддер и реранкер OpenRouter: число попыток — одно правило (E16, реестр № 196)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `OpenRouterEmbedder`, `OpenRouterReranker` | `MaxRetries` (3) молча перезаписывал `Retry.MaxAttempts`: при `Retry.MaxAttempts = 5` или `1` попыток было 4 | попытки — `Retry.MaxAttempts`, по умолчанию 4, как прежде; `MaxRetries` — `[Obsolete]`-адаптер над `Retry` (чтение `MaxAttempts - 1`, запись меняет `Retry`) | `RetryRuleTests.OpenRouter*_Attempts_AreRetryMaxAttempts` (по 3 случая), `OpenRouter_DefaultAttempts_AndMaxRetriesAdapter` |

Что изменится у потребителя: заданное `Retry.MaxAttempts` начинает действовать; код с `MaxRetries` работает и получает предупреждение CS0618.

### Поток SSE: зацикливание — по числу кадров и длине повторенного текста (E14, реестр № 195)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi`, детектор зацикливания | 300 одинаковых кадров подряд любой длины — «зацикленный ответ»; линия таблицы Markdown из 300 «-» обрывала ответ | не меньше 300 одинаковых кадров подряд и не меньше 2000 символов повторенного текста | `SseStreamTests.RepeatedShortFrames_UnderLoopText_AreNotALoop` (4 случая), `RepeatedFrames_OverLoopText_AreALoop` (2) |

Что изменится у потребителя: повтор коротких кадров («-», пробел, «---») до 2000 символов больше не обрывает ответ; повтор из 300 кадров по 3 символа ловится позже — на 667-м кадре.

### Поток SSE: ошибка поставщика внутри потока — отказ с кодом и текстом (E13, реестр № 195)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi`, кадр с полем `error` (OpenRouter: сбой поставщика, 429 после отправленного 200) | текст и код терялись: «генерация не завершилась корректно… finish_reason='error'» или «без данных и без finish_reason»; любой такой отказ считался обрывом связи и повторялся (в том числе 402) | `LlmRequestException` с кодом и текстом поставщика, как у ответа с этим кодом (`LlmRequestException.FromStreamFrame`): 429 и 5xx повторяются, 401/402/403 — нет; код не числом — отказ без кода, не повторяется | `SseStreamTests.ErrorInsideStream_*` (5 кадров), `RateLimitInsideStream_IsRetriedLikeHttp429`; `ModelFailureTests.ErrorInsideStream_HasFailureOfItsCode` |

Что изменится в MAS: 429 внутри потока приходит как `LlmFailure.RateLimit` (было `Network`), 402 — `Access`; текст поставщика — в сообщении ошибки. Отказ без числового кода (`"code":"invalid_request_error"`) по-прежнему `Network` в порте — общая таблица кодов делается в № 196.

### Поток SSE: null в числовом поле — «нет данных», а не обрыв потока (E12, реестр № 195)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi`, разбор кадра: `usage.*_tokens`, `cached_tokens`, `reasoning_tokens`, `tool_calls[].index`, `images[].index` | `null` или не число → `InvalidOperationException`; весь поток и уже полученный текст терялись | `null`, нет поля или не целое число → нет данных (для `Usage` — 0, для `index` — как без поля); не число пишется в журнал предупреждением | `SseStreamTests.NullNumber_IsNoData_StreamSurvives` (7 кадров), `UsageNumbers_AreRead_NullsAreZero` |

Что изменится в MAS: ответ с `cached_tokens: null` у провайдера больше не превращается в ошибку вызова; расход по такому кадру — 0 кешированных токенов.

### Поток SSE: событие из нескольких строк data: (E11, реестр № 195)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi`, разбор потока | каждая строка `data:` разбиралась отдельным JSON; событие из нескольких строк терялось молча (0 кадров) | строки `data:` до пустой строки склеиваются через `\n` в одно событие; комментарии и `id:` внутри события его не рвут; последнее событие без пустой строки в конце потока не теряется | спецификация SSE (HTML Living Standard, 9.2.6); `SseStreamTests.MultiLineEvent_IsOneFrame` (4 тела) |

Что изменится у потребителя: ничего для однострочных событий (OpenRouter, OpenAI); многострочные события начинают доходить.

### Поток SSE: срок молчания сервера — один, из настройки (E6, реестр № 195)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ChatLLMApi`, чтение строки потока | поверх `IdleTimeoutSettings` свой неизменяемый срок 60 с: настройка 120 с при молчании сервера 65 с обрывала поток на 60-й секунде («ReadLineAsync таймаут (60 сек)») | срок строки — `IdleTimeoutSettings.IdleTimeout`; при `IdleTimeoutSettings.Disabled` — без срока строки (остается срок всего запроса) | `SseStreamTests.LineIdleLimit_*`, стенд `wire/stall`: Idle 120 с, молчание 65 с — ответ пришел |

Что изменится в MAS: настройка простоя дольше 60 с начинает действовать; с выключенным надзором простоя поток больше не обрывается через 60 с молчания.

### Реранкер на модели: в выдаче только названные документы (E31, реестр № 207)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `LlmReranker` (разбор ответа модели) | брались все числа подряд: номера пунктов списка, порядковые и числа из пояснений; на «1. [3] / 2. [1] / (2-й не подходит)» выдача [1, 3, 2] | метки `[N]`, если модель их повторила, иначе отдельные числа вне скобок и без номеров пунктов; на тот же ответ — [3, 1] | `LlmRerankerTests.Ranking_TakesDocumentNumbersOnly` (10 ответов) |

Что изменится у потребителя: документы, которые модель отвергла в пояснении, больше не получают оценку выше нуля.

### Проверка галлюцинаций: несостоявшаяся проверка — отказ (E30, реестр № 207)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `HallucinationGuard.CheckAsync` | исключение в проверке — `Pass(0.5)`; пустой запрос или ответ — `Pass()` | `Fail` с причиной «проверка не выполнена: …» и оценкой 0; отмена — исключение | `HallucinationGuardTests` (4 случая) |

Что изменится у потребителя: агент с `WithGuard(new HallucinationGuard(…))` при сбое модели сходства или пустом ответе получает отказ guard, а не пропуск. В AIF guard не используется; в MAS — проверить, подключён ли.

### Приёмка шага в движке plan — параметр, по умолчанию выключена (E29, реестр № 207)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `PlanningEngineAdapter` (`plan`) без `acceptance` | работали маркеры отказа (`DefaultStepValidator`): готовый ответ со словом «timeout», «ошибка», «exception», «blocked» отвергался, шаг уходил на повтор и перепланирование | приемки нет: результат шага идет дальше с исходом `StepVerdictKind.Skipped` («не проверялся», не «принят»); сбой исполнения шага по-прежнему ведет на повтор | `EngineAcceptanceTests.NoAcceptanceOption_StepAnswerGoesOn_NoRetry` (4 ответа) |
| `acceptance: markers` (новое значение) | — | прежние маркеры как явный режим | `MarkersOption_IsExplicitOldMode_StepRetried` |
| `PlanningAgentBuilder` (AI.LLM) | — | `WithoutStepAcceptance()`; без него построитель, как прежде, ставит `DefaultStepValidator` | — |

Что изменится в MAS: план через движок `plan` без `acceptance` больше не повторяет шаги, чей ответ содержит слова-маркеры; число вызовов модели на такой план меньше. Прежнее поведение — `"acceptance": "markers"`.

### Матрица моделей: ответ без предела занимает предел ячейки

| Место | Было | Стало | Эталон |
|---|---|---|---|
| допуск ячейки `ModelPort.Routed(matrix, …)` при `ModelAsk.MaxTokens = null` | в окно проверялся только вход (ответ считался нулём): ячейка с малым окном допускалась, провайдер отвечал переполнением | вход + `maxOutputTokens` ячейки ≤ `contextWindow`; такую ячейку маршрутизатор пропускает | `MatrixRoutingTests.Window_HoldsInputPlusAnswer_UnsetAnswerIsCellLimit` (5 случаев), `Window_NoCellHoldsInputPlusCellAnswer_NoAdmissibleCell` |

Решение владельца 17.12. Что изменится у потребителя: длинный запрос без `MaxTokens` идёт мимо ячеек, где вход и предел ответа не помещаются в окно; если таких нет — `InvalidOperationException` («нет допустимой ячейки») вместо сбоя провайдера. Старые адаптеры (`Routed(chains)`, `ProviderPreference`) пишут ячейки без предела, их поведение не меняется (`OldChains_LongInputWithoutAnswerLimit_StillAdmitted`).

## 2026-12-17 — версия 4.1.0

### Версия пакетов

| Пакеты | Было | Стало |
|---|---|---|
| все обычные пакеты AIF (`Directory.Build.props`) | 4.0.0 | 4.1.0 |
| `AI.Agents.Contracts`, `AI.Agents.Interop` (предварительные) | 0.1.0-preview.1 | 0.2.0-preview.1 |

Interop по-прежнему требует точную версию `AI.LLM` — теперь `[4.1.0]`. В версию вошли записи этого дня ниже (E1, E28, E40, ось «режим»). Пакеты на nuget.org не выкладывались: выкладка — ручной запуск `publish-nuget.yml`.

### Матрица моделей: ось «режим» (схема 2, реестр № 191)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| схема раздела `aif` | версия 1: цепочка на роль, провайдеры — только строки в ячейках | версия 2: `modes` (режим с полем `outboundAllowed`), `providers` (`outbound` и допустимые `modes` — одно место допуска провайдера), цепочки на пару «роль × режим». Ячейка поле `modes` может сузить, не расширить. Версия 1 читается как один режим `work`. `ModelMatrix.CurrentSchemaVersion` 1 → 2 | `MatrixModeTests.SchemaV1_ReadAsSingleWorkMode` |
| `ModelAsk.Mode` (новое) | режима не было | `null` — `work`; незнакомый режим — итог `LlmFailure.UnknownMode`, модель не вызывается; пустая цепочка пары — `LlmFailure.RoleUnavailable` | `UnknownMode_RefusedByCode_NothingCalled`, `EmptyChain_RoleUnavailable_RefusedByCode_NothingCalled` |
| выбор ячеек (`ModelPort.Routed(matrix, …)`) | роль → цепочка → допуск ячеек | режим → цепочка пары → допуск (режим, условия, выключение) → политика. Режим решается в одном месте до политики; в запросе политики (`OrderRequest.Mode`) только ячейки режима, чужую ячейка она вернуть не может (`PolicyRefusal.ForeignCell`) | `EachMode_CallsOnlyItsCells_InFileOrder`, `Contour_PolicyPutsOutboundCellFirst_Refused_OutboundNeverCalled` |
| проверка при загрузке | — | ошибки `UnknownMode`, `UnknownProvider`, `UndeclaredPair` (пара не объявлена; недоступность — пустая цепочка `[]`), `OutboundInClosedMode` (внешний провайдер в режиме без выхода наружу) | `Validator_BrokenModeData_LoadError` (12 случаев) |
| старые `ModelPort.Routed(chains)` и `ProviderPreference` | — | матрица с одним режимом `work`, порядок вызовов прежний. Новый `[Obsolete]`-адаптер `ModelPort.Routed(role, model, ProviderPreference, portOf)`: ячейка на провайдера из `Order` без `Ignore`; `Sort`, `Quantizations`, `RequireParameters` — `NotSupportedException` (выбор на стороне OpenRouter) | `OldChains_OneWorkMode_SameCallOrder`, `OldProviderPreference_*` |

Живая проверка — `Demo/ModelMatrix` (`modes`): три режима на заглушках, журнал вызовов, в `contour` внешних вызовов 0 при политике, которая ставит внешние ячейки первыми.

Что изменится у потребителя: файлы схемы 1 читаются как прежде. Кто писал `schemaVersion` через `ModelMatrix.CurrentSchemaVersion` с разделом схемы 1, должен писать `1` (константа теперь 2). Новые коды `LlmFailure.UnknownMode`, `RoleUnavailable` в старой форме (`ToException`) — HTTP 500, обратно — `Other`. В AIF не переносится: ключи и пулы, наценка, биллинг, данные и обученный выбор роутера, правила провайдеров продукта — они остаются за `IModelOrderPolicy`.

### Стоп-слова: отрицания больше не выбрасываются (E40, реестр № 211)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `RussianStopWords.Default` (`ProbabilityDictionary.GetWords`, `BM25`, `TFIDF`, `nlp.words(…, drop_stop_words)`, Атлас) | «не», «ни», «без», «безо», «никогда» — стоп-слова: «он не пришёл» давало токен `пришел`, и BM25 не отличал «пришёл» от «не пришёл» | отрицания остаются токенами; их перечень — данные `RussianStopWords.Negations` (не, ни, нет, без, безо, никогда, нигде, никуда, никто, ничто, ничего, никак, нисколько, нельзя), тест не пускает их в стоп-лист. Стоп-лист 383 → 378 записей | `StopWordsTests.Negated_And_Plain_Queries_Rank_Differently`, `Negations_Are_Never_Stop_Words` |

Списков стоп-слов в AIF один на язык: русский — `RussianStopWords`, английский — Атлас (20 слов, отрицаний нет); храповик `StopWordsRatchetTests`.

Что изменится у потребителя (MAS: поиск BM25 по окнам библиотеки, `Stems`; MM `DriveSearch`): запросы и документы с отрицаниями получают лишний термин, порядок выдачи по таким запросам изменится — документ с «не»/«без» поднимается выше по запросу с отрицанием. Прежний набор: `ProbabilityDictionary.stop = [.. RussianStopWords.Default, .. RussianStopWords.Negations]`.

### Приёмка шага моделью: принято только явное «да» (E28, реестр № 207)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `LlmStepValidator` (`acceptance=model` в движке `plan`, `PlanningAgentBuilder.WithLlmStepValidator`) | принимались «Не удовлетворяет», «НЕ соответствует критерию», «Отклонено», «Это не так», «Result: no», «Данные неверны», пустой вердикт и любой текст без подстроки «нет»; «Notably, yes» отвергалось | вердикт — поле `StepVerdict` (`Accepted`, `Rejected`, `Unparsed`, `NotChecked`) с причиной, разбор в одном месте `StepVerdict.Parse`. Принят только ответ из одного слова «да»/«yes» или объект по схеме с `verdict: "yes"`; «нет»/«no» — `Rejected`; пустое, фраза и мусор — `Unparsed` (не принято) | `StepValidatorTests.LlmStepValidator_OnlyExplicitYesIsAccepted_Refusals`, `…ExplicitYes_IsAccepted` |
| То же, у шага нет ни критерия, ни описания | принято без проверки | `NotChecked` — не принято | `…NoCriterion_IsNotChecked_NotAccepted` |
| Движок `plan` с `acceptance=model`, модель судьи умеет структурированный вывод | вердикт словом, разбор текста | вердикт по схеме `{"verdict":"yes"|"no","reason":"…"}` (`response_format`); текст — объявленный запасной путь (`StepVerdict.FromText`, предупреждение в журнал) | `EngineRolesTests.Plan_StepAcceptance_GoesToJudgeModel` |
| Отказ приёмки в плане | шаг не принят без причины | причина (`приёмка: Unparsed: …`) в `StepExecutionResult.Verdict`, в памяти шага и в причине перепланирования | `PlanningAgent_RejectedStep_CarriesVerdictReason` |

Новое: `StepVerdict`, `StepVerdictKind`, `IStepJudge` (вердикт с причиной; `IAsyncStepValidator.IsSuccessAsync` остался и отвечает `Verdict.IsAccepted`), перегрузки `LlmStepValidator(…, structuredVerdict)` и `PlanningAgentBuilder.WithLlmStepValidator(judge, settings, structuredVerdict)`, `StepExecutionResult.Verdict`.

Что изменится у потребителя (MAS): шаги, которые судья «принимал» неразборчивым ответом, теперь не принимаются и уходят на повтор, затем на перепланирование. Если модель судьи отвечает фразой вместо одного слова, это будет видно как `Unparsed` с текстом ответа.

### Запрос через контракт: провайдеру уходят только заданные параметры (E1, реестр № 193)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ModelAsk.ToSettings()` без начальных настроек, `ModelPort.Fixed(client, caps)` без `settings` | провайдеру уходили `temperature 0.1`, `max_tokens 3012`, `top_k 20`, `min_tokens 8`, `repetition_penalty 1.05`, `top_p 0.95` из конструктора `GenerateSettings`; длинный ответ молча обрывался на 3012 токенах | уходит только заданное в `ModelAsk` (`Temperature`, `MaxTokens`); остальное провайдер берёт по своим умолчаниям. Начало — новое `GenerateSettings.ProviderDefaults()` | `ProviderParametersTests` (каждый клиент провайдера, тело запроса) |
| Движки `react` (нативно и текстом) и `plan` с приёмкой `acceptance=model` через порт | шаг ReAct — `max_tokens 1200`, `temperature 0.1` (текстом — 800 и 0), план — 4096 и 0.2, приёмка — 16 и 0 | ни температуры, ни предела: всё задают порт и провайдер (`EngineModels.Settings`) | `EngineSettingsTests` |
| `new GenerateSettings()` у прямых пользователей AI.LLM | значения выше | без изменений; для пустых настроек — `GenerateSettings.ProviderDefaults()` | `ProviderParametersTests.OldConstructor_KeepsItsValues` |

Новое: `PlanGeneratorConfig.Settings`, `PlanGeneratorBuilder.WithSettings`, `PlanningAgentBuilder.WithPlannerSettings` — начальные настройки запроса плана; без них план идёт с прежними `Temperature` и `MaxTokens`.

Что изменится у потребителя (MAS, «Кокон»): ответы через порт больше не обрываются на 3012 токенах и не идут с температурой 0.1 — длина и стиль ответов станут умолчаниями провайдера. Кто хочет прежнего, задаёт `ModelAsk.MaxTokens`/`Temperature` или начальные настройки порта. Обрыв по пределу по-прежнему доходит до вызывающего полем: `LlmAnswer.Status = Truncated` (`finish_reason length`, `MAX_TOKENS`). Начальные настройки, собранные `new GenerateSettings { … }`, несут старые значения конструктора — собирайте их от `ProviderDefaults()`.

## 2026-12-09

### Разбивка на предложения: знаменатель составной единицы — не сокращение

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `SentencesTokenizer` (таблица `SentenceAbbreviations`) | «с.», «ч.», «м.» и другие сокращения таблицы узнавались и после «/»: в «0,05 м/с. Далее» точка считалась точкой сокращения, и два предложения склеивались в одно | после «/» сокращения нет: точка после «м/с», «км/ч» — точка после слова, конец предложения | `SentencesTokenizerTests.AbbreviationsInContext` |

## 2026-12-08

### Запись агента `AgentDefinition`: обязательные About (с DoesNot) и Tools

Сборка `AI.Agents.Contracts` не публикуется (IsPackable=false), ссылок из продуктов нет. MAS сверяет по этой записи при сдвиге пина.

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `AgentDefinition.About` | `About?`, необязательно; `null` — есть только `Role` | `required About`; `null` — `ArgumentNullException`, пустой `Does` — `ArgumentException`, отсутствующий или пустой `DoesNot` — `ArgumentException` (в коде, через `with` и при чтении JSON). `About.FromText(…)` для агента больше не годится: в нем нет `DoesNot` | `AgentDefinitionTests.About_*` |
| `AgentDefinition.Tools` | `IReadOnlyList<string>?`; `null` — без инструментов | `required IReadOnlyList<string>`; без инструментов — пустой список `[]`; `null` — `ArgumentNullException`, пустое имя — `ArgumentException` с номером позиции. В JSON поле обязательно | `AgentDefinitionTests.Tools_*` |
| `AgentDefinition.Instructions` | `required AgentInstructions`; без поля JSON не читался | `AgentInstructions?`; `null` — своих инструкций нет, движок ведет агента по `Role` и `About`. Заданные инструкции — по-прежнему ровно одно из `Key`/`Text` | `AgentDefinitionTests.Instructions_*` |

## 2026-12-05

### КИХ-фильтр методом окна: один канон `AI.DSP.FIR.FirWin`

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `FirWin.Design` (новый) | — | оконный sinc как `scipy.signal.firwin`: ФНЧ, ФВЧ, полосовой, режекторный, многополосный, нормировка в центре первой полосы пропускания | `FirWinGoldenTests` (scipy firwin, 6 случаев) |
| `KaiserFir.LowPass` | свой оконный sinc | `gain · FirWin.Design` с окном Кайзера; результат прежний | `KaiserLowPass_IsFirWinTimesGain` |
| NWaves `DesignFilter.FirWinLp/Hp/Bp/Bs`, `FiltersDecomp.FIRSincImpulseResponse` | четыре копии sinc-формулы | адаптеры над `FirWin` (без нормировки, окно NWaves); результат прежний. Частота среза вне (0, fd/2) теперь — `ArgumentException` | `FiltersDecompSinc_IsFirWinWithoutScale` |

Хэмминг канона окон — «оптимальный» (α = 0,53836); для совпадения со scipy `hamming` передайте `WindowFunctions.GeneralHamming(n, 0.54)`.

### Квадратурная демодуляция: причинный режим канона (SignalLabs)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `QudratureDemodulation(f0, sr, cutoff)` и `siglab.quadrature` | свой смеситель и свой фильтр по отсчетам; состояние фильтра переходило из вызова в вызов, а фаза несущей начиналась с нуля заново | причинный режим канона `FastHilbert.IQ(…, IqFiltering.Causal)` (IirDesign + sosfilt); каждый вызов — блок с нулевого состояния. Первый вызов дает прежний результат; второй и далее — как первый | тесты `IqDemodGoldenTests.CausalIq_MatchesScipySosfilt` (scipy sosfilt), `QuadratureCanonTests` |

### Состояние V2, сохраненное до полных имен (решение В1)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `Module.LoadStateDict`, `OnnxV2.LoadStateDict` — файл со старыми ключами без столкновений (`proj.weight` у `block.proj.weight`) | ключ не находился: параметр оставался неинициализированным, `strict` отказывал | ключ переводится на полное имя, в `Trace` предупреждение «старый ключ → новый, пересохраните» | тест `StateDictLegacyKeysTests.OldKeys_NoCollision_TranslatedWithWarning` |
| То же — старый ключ, под которым лежали два параметра (`q_proj.weight` у `self_attn` и `cross_attn`) | загрузка без ошибки, один из параметров не загружался | `InvalidDataException`: «модель сохранена с потерей данных (столкновение ключей …), пересохраните»; сопоставление ключей одно на оба загрузчика — `Module.MapStateKeys` | тест `StateDictLegacyKeysTests.OldKeys_Collision_ExplicitErrorNamingTheKeys` |

### Матрица «модель × провайдер» (реестр № 191, шаги б–и)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `CooldownPool` (ключи С2б, прокси, ячейки матрицы) | срок карантина вышел — счёт отказов обнулялся, элемент снова терпел N отказов | срок вышел — проба: счёт на пороге минус один, первый же отказ снова отправляет в карантин, удача обнуляет счёт; в снимке `PoolEntryHealth.IsProbe`. У пулов ключей (`ApiKeyPool`, N = 1) поведение то же, что было, добавилась отметка пробы | тесты `KeyRotationTests.CooldownPool_SameRuleForRoutes_ThresholdNearestAndReset`, `ApiKeyPool_AfterCooldown_KeyIsProbed` |
| `ModelPort.Routed(chains)` | свой порт по ролям (`RoutedModelPort`) | `[Obsolete]`-адаптер: строит матрицу из цепочек (ячейка на модель, без цены и выключения) и идёт через маршрутизатор матрицы; порядок вызовов, модель итога и расход прежние; в итоге появилось `LlmAnswer.Routing` | тесты `RoutedModelPortTests`, `OrderPolicyTests.ObsoleteChains_SameOrderAsBefore_ViaMatrix` |
| `OpenRouterProviders.*` (17 классов) | зашитые списки провайдеров | `[Obsolete]`: порядок провайдеров — данные продукта в матрице | — |

### Скрипт: общий механизм выведенных параметров (этап 4, задел REPL)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| Выведенный из употребления параметр функции скрипта | каждый модуль делал сам: `ml.svm` и `ml.linear_cls` принимали `lr`, `epochs` и писали предупреждение в описание результата; проверка до запуска ничего не видела | `ScriptParam(…, Retired = "причина")`: параметр обязан быть необязательным (иначе отказ при регистрации), проверка до запуска выдаёт предупреждение AIS2303 с причиной, в сигнатуре помечен «(не действует)»; `ml.svm` и `ml.linear_cls` переведены | тесты `LanguageStyleTests.RetiredParameters_UseTheCommonMechanism`, `RetiredArgument_IsWarnedAtCheck` |

### Геометрия: общие пороги — именованные константы Eps (решение В5)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| EPA, GJK, эскиз, выборка направлений, гомография | число `1e-300` в 7 местах как защита знаменателя | `Eps.Tiny` | — |
| GJK (вершина симплекса), объём сетки, булевы операции полигонов, гомография (младшее сингулярное число) | `1e-12` в 4 местах как порог вырожденности накопленной величины | `Eps.Accumulated` | — |
| Контакты капсул и рёбер ящиков | `1e-6` в двух местах как квадрат синуса угла почти параллельных осей | `Eps.NearParallel` | — |
| Храповик допусков вне Eps | 36 | 21: остались параметры одного алгоритма (ряды Тейлора, решатель эскизов, квадратура, GJK/EPA) | — |

### Пресет PyTorch для трансформера и полные имена параметров (V2, решение В1)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `TransformerEncoderLayer`, `TransformerDecoderLayer` | умолчания V2 (Pre-LN, GELU) — единственный путь; чтобы повторить PyTorch, параметры надо было знать и задать руками | `LikePyTorch(dModel, nHead, …)`: Post-LN, ReLU и вход (T, B, E), как `torch.nn.TransformerEncoderLayer` / `TransformerDecoderLayer` (`batch_first=False`); свойство `BatchFirst` у слоёв (умолчание `true`, стеки копируют его у прототипа); умолчания V2 не изменились | torch 2.10, eval: выход совпадает до 1e-5 |
| `Module.NamedParameters`, `NamedBuffers`, `StateDict`, `LoadStateDict` | имя вложенного параметра теряло все уровни, кроме последнего: у декодера `self_attn.q_proj.weight` и `cross_attn.q_proj.weight` оба назывались `q_proj.weight`, `StateDict` затирал одно другим | полный путь от модуля, как `named_parameters` PyTorch; для глубины 0–1 имена прежние | тест `StateDict_NestedNames_AreFullPaths` |

### Даты: одна точка разбора, культура ru (решение Р13; реестр № 125)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `date.parse` без формата | инвариантная культура: «03.04.2026» → 4 марта | канон `AI.Script.Std.DateText`: ISO, затем русская запись цифрами (день впереди), месяц словом, общий разбор ru-RU; «03.04.2026» → 3 апреля | тесты `TextAndDateTests` |
| `table.clean`, приведение ответа модели к схеме (`date`), извлечение дат из документов | три своих набора форматов; `DocDates` — отдельный разбор месяцев словом | все через `DateText.TryParse`; «15 марта 2026 г.» понимают все три | — |
| Общий разбор .NET (запасной путь в `table.clean` и в схеме) | читал числа датами: «1,5» → 1 мая текущего года, «10.005» → 5-й год, «1 234,5» → 234-й | результат принимается, только если в тексте есть его четырёхзначный год; иначе «не дата» | — |

### Остаток NWaves: Ремез — в канон КИХ, WAV — в AI.DSP.IO (реестр № 63)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| Равноволновый КИХ (Паркс — Макклеллан) | `AI.BackEnds.DSP.NWaves.Filters.Fda.Remez` | канон `AI.DSP.FIR.Remez`; старый тип — `[Obsolete]`-наследник без логики; границы полос обязаны возрастать (раньше обратный порядок молча давал сетку назад) | `scipy.signal.remez`, 4 случая, до 1e-6 |
| `FiltersDecomp.FIRRemezImpulseResponse` | верхние границы полосы передавались переставленными (`f2_stop` как граница пропускания, `f2_pass` как граница подавления): при значениях по умолчанию 4,2 шло перед 4 | границы на своих местах: пропускание `f1_pass…f2_pass`, подавление до `f1_stop` и от `f2_stop` | тест АЧХ полосового фильтра |
| Чтение и запись WAV | `NWaves.Audio.WaveFile`: блоки искались побайтовым перебором, IEEE float 32 читался как целые, 8 бит без нормировки писались со знаком, громкий отсчёт 1.0 переходил в −1 | канон `AI.DSP.IO.WavFile.Read` / `Write` (`WavAudio`): обход блоков RIFF (LIST и прочие пропускаются), PCM 8/16/24/32 и IEEE float 32, WAVE_FORMAT_EXTENSIBLE, запись ограничена полной шкалой; 24 бита без нормировки — код в [−2²³, 2²³), а не ×256; `WaveFile` — `[Obsolete]`-адаптер | `scipy.io.wavfile`: чтение 6 случаев, запись 8 и 16 бит побайтово |
| `audio.*` в скрипте (WAV) | NWaves через `WaveFile`, своё ограничение шкалы | канон `WavFile`; читается и WAV IEEE float 32 | — |

### CSV: один автомат разбора и одна точка разбора чисел (решение Р13; реестр № 124)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `read_csv`, `Csv.Parse` | свой автомат кавычек, отдельный от потокового `CsvStream`; поведение на кавычках и переводах строк могло расходиться | один автомат `CsvStream` на оба пути | тесты `CsvParseTests` |
| числа в CSV | только машинная запись: «1 234,5», «99,25», «12 %» оставались строками, VAR и регрессия пропускали такие колонки | машинная запись, иначе `DecimalText` с локалью ru: «1 234,5» → 1234.5, «12 %» → 0.12 | — |
| `DecimalText.TryParse` (`dec.parse`, `table.clean`) | «01.02.2024» разбиралось как число 102,2024 | повторный разделитель дробной части — не число; дата остаётся текстом | — |

### Текст: нормализация, слова и предложения (решение Д16, ошибки Т1, Т2, Т5)

Затрагивает поиск: BM25, TFIDF, ProbDictHash, WordTokenizer, `nlp.*` и поиск MAS по библиотеке.

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `TextStandard.Normalize` | любое вхождение слова «base64» отключало нормализацию всего текста: регистр, переводы строк и знаки оставались, слова на стыке строк склеивались (`форматданных`), BM25 не находил слово | длинные куски base64 распознаются по содержимому (≥ 40 знаков алфавита base64 с цифрой, строчной и заглавной) и остаются как есть, остальной текст нормализуется | — |
| `TextStandard.OnlyCharsAndDigit`, `OnlyChars`, `OnlyRusChars`; `ProbabilityDictionary.GetWords`; `nlp.words` | знак между словами удалялся: «ключ/значение» → `ключзначение`, «3.14» → `314` | знак — граница слова: `ключ значение`, `3 14`; куски base64 в словах не участвуют | — |
| `nlp.sentences`, `nlp.summarize`, `TextSummarization.Summarization` | своя разбивка: «Работал в США. Потом вернулся.» → «…в СШ Потом…», выбрасывались скобки и инициалы, текст рвался на «руб.», «См.», «ст.» | канон `SentencesTokenizer` (правило сокращений, многоточие, кавычки); `TextSummarization.GetSeqs` — `[Obsolete]`-адаптер на него | тесты сокращений `SentencesTokenizerTests` |

### Операция без ядра на GPU — явный отказ (V2)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| Точная GELU (`GELU()`, `approximate: "none"`) и любая поэлементная операция без ядра на CUDA | `NotSupportedException` «CudaStorage.AsSpan не поддерживается» из глубины управляемого ядра | `NoKernelException` (наследник `NotSupportedException`) с именем операции и устройства и подсказкой: CPU или `approximate: "tanh"`; подмены формулой нет | — |

### Квадратурная демодуляция FastHilbert на каноне БИХ

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `FastHilbert.EnvelopeIQ`, `PhaseIQ`, `IQ`; `AM.Demodulate` | ФНЧ — устаревшая АЧХ аналогового Баттерворта, наложенная через БПФ всего сигнала (`Filters.ButterworthLowCFH`, без предыскажения частоты, с фазовым сдвигом) | цифровой Баттерворт 5-го порядка со срезом f0 (`IirDesign`) с нулевой фазой (`FilterZeroPhase`); огибающая и фаза другие; несущая не ниже частоты Найквиста — `ArgumentException` | `scipy.signal.butter` + `sosfiltfilt`, до 1e-9 |

### СВЧ и УЧП: общая математика в ядре (реестр № 187)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `Tr38901Channel` — ёмкость MIMO (ln det матрицы Грама) | свой комплексный Холецкий без проверки: не положительно определённая матрица давала NaN | `CholeskyDecomposition.LogDeterminantHermitian` (вещественное вложение, то же разложение ядра); не положительно определённая — `InvalidOperationException`. Матрица I + s·H·Hᴴ всегда положительно определена, ёмкость совпадает до округления (~1e-15) | `numpy.linalg.slogdet` |
| `GridTerrain.GroundHeightAt`, `ClutterHeightAt`, `SrtmTile.HeightAt`, `LidDrivenCavity` (скорость в точке) | три своих формулы билинейной интерполяции | `GridInterpolation` в ядре; значения совпадают до округления (~1e-16) | `scipy.interpolate.RegularGridInterpolator` |
| Квантили покрытия (`SinrPercentileDb` и др.) | взвешенный квантиль с единичными весами | `Quantile.Of(…, QuantileMethod.InvertedCdf)`; значения те же | `numpy.quantile(method="inverted_cdf")` |

### Ручные спуски: веса синтетического контроля и численный градиент (реестр № 75)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `SyntheticControl.Build` — веса доноров | свой проекционный градиентный спуск с проекцией на симплекс: 5000 шагов с фиксированным шагом, останов по сдвигу 1e-12; на плохо обусловленных донорах веса не доходили до оптимума | задача квадратичного программирования min ‖D·w − y‖² при w ≥ 0, Σw = 1 решается точно каноном `QpSolver`; при вырожденной задаче (доноров больше периодов) — веса с наименьшей нормой (добавка 1e-10·след/m к диагонали); не найден оптимум — `InvalidOperationException`. Веса, синтетический ряд, эффект и p-значение плацебо могут измениться | условия Каруша — Куна — Таккера |
| `GradientDescent.PartialDerivatives` (AI.ML.DataHandling) | односторонняя разность с абсолютным шагом `Step` (ошибка порядка шага) | центральные разности канона `NumericalDifferentiation.Gradient`; `Step` — относительный шаг (при |xᵢ| ≤ 1 — абсолютный); итоги `Decent` точнее | аналитический градиент |

### Контракт агентов: кешированные и рассуждающие токены, Retry-After (Ф1в, реестр № 82, № 191)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ModelUsage` из ответа AI.LLM (`ModelTranslationTable`, `PlanningEngineAdapter`) | кешированные токены входа и токены рассуждения терялись при переводе | `ModelUsage.CachedInputTokens`, `ModelUsage.ReasoningTokens`; провайдер не сообщил (0) — `null`, а не 0 | — |
| Сумма расхода за ход (`RoutedModelPort`, `ReActRun`) | две своих суммы, каждая только по входу, выходу и цене | одно правило `ModelUsage.Sum`: необязательная часть `null`, только если её не сообщила ни одна сторона | — |
| `LlmAnswer` при отказе 429/503 | заголовок Retry-After пропадал | `LlmAnswer.RetryAfter` | — |

### Штраф L1/L2: ошибка знака и один канон (реестр № 75)

Канон — `AI.Statistics.ElasticNet` в ядре: `Fit` — эластичная сеть координатным спуском с остановкой по зазору
двойственности, как `sklearn.linear_model.ElasticNet` (коэффициенты совпадают до 1e-7 на пяти сочетаниях α и
доли L1, `Golden/elastic_net.json`); `PenaltySubgradient` — l1·sign(w) + l2·w для собственных спусков.

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `MultipleRegression.TrainGrad(data, y, epoch, lr, l1, l2)` | к производной прибавлялась константа l1 вместо l1·sign(w) (веса сдвигались на lr·l1·n за эпоху в одну сторону); накопленная производная не сбрасывалась между эпохами; в производной — немасштабированные признаки и выход за массив на последнем признаке | `[Obsolete]`-адаптер на новый `TrainElasticNet`: та же цель Σ½(ŷ − y)² + l1‖w‖₁ + ½l2‖w‖² решается точно (α = (l1 + l2)/n, ρ = l1/(l1 + l2)); свободный член не штрафуется; `epoch` и `lr` не действуют | sklearn `ElasticNet` |
| `ValueDictRegressor.Upd(lr, l1, l2, momentum)` (обучение векторов `States2Vector.Tuning`) | к градиенту прибавлялась константа l1 | l1·sign(w): при том же обучении другие векторы | — |
| `Margin.GetAverageMarginWithGradient` | своя формула штрафа (верная) | канон; результат тот же | — |

## 2026-12-03

### OpenBLAS — необязательный ускоритель через OpRegistry (Н8)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `MatMul`, `Linear`, `Conv2d`, `ConvTranspose2d` (V2, CPU) | 27 прямых вызовов `CpuBlas`; без управляемой сборки OpenBlasSharp (а не только нативной libopenblas) первый вызов падал с `TypeInitializationException`, в том числе свёртки на маленьких входах, которым BLAS не нужен | ускоритель берётся из `OpRegistry.TryGetSgemm(DeviceType.Cpu)`; без любой из двух частей OpenBLAS ядра нет, и считается управляемым кодом; `OpRegistry.RegisterSgemm` заменяет или убирает ускоритель | тест: сборка загружается в изолированный контекст без OpenBlasSharp и без libopenblas — результат совпадает с OpenBLAS до 1e-4 |

### Устаревшие деревья поиска — адаптеры на каноне ближайших (№ 80, решение владельца)

Три дерева остаются под прежними именами как `[Obsolete]`-адаптеры на `NearestNeighbors.TopK` без своей логики;
удаление — в 5.0. В канон добавлена перегрузка `TopK(точки, расстояние до запроса, k, out расстояния)`, на ней же
метод эталонов `NN` и карта Кохонена.

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `MetricsTools.BallTreeNode.KNearestNeighbors` | дерево шаров: отсечение по неравенству треугольника неверно с квадратом расстояния (соседи терялись), точки на одинаковом расстоянии от центра зацикливали `BuildTree` | точный перебор с той же функцией расстояния, по возрастанию, при равенстве — меньший номер; `BuildTree` ничего не делает, `Center`, `Radius`, `Left`, `Right` не заполняются | перебор «расстояние, номер» |
| `MetricsTools.KDTree.NearestNeighbor` | KD-дерево; без `Dist` — исключение | точный перебор; без `Dist` — евклидово; кандидат `best` остаётся ответом, если никто не ближе (как прежде); `Root` — `null` | перебор |
| `Clustering.BallTree` | KD-дерево под именем дерева шаров | точный перебор (евклидово), при равенстве — меньший номер | перебор |

### Перемешивание и разбиение выборки: одна реализация в ядре (№ 49, 50)

Канон перемешивания — Фишер — Йетс сверху вниз (`AI.Extensions.ShuffleExtensions`: `Shuffle(Random)`,
`Random.Permutation(n)`), как `numpy.random.shuffle` и сэмплер V2. Разбиение — `AI.Statistics.DataSplit`
(`TrainTest`, `KFold`, `StratifiedKFold`, `Fold`) по алгоритмам sklearn; без перемешивания номера совпадают со
sklearn точно, с перемешиванием совпадает алгоритм (генератор у numpy другой).

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `ShuffleExtensions.Shuffle(seed)` | проход снизу вверх: при том же зерне другая перестановка, чем у numpy и V2 | сверху вниз (решения Я1/М13: последовательность при том же зерне может меняться) | порядок обменов как у numpy; совпадает с прежним `RandomSampler` V2 |
| Обучение V2, `nn.fit`, `ml.split`/`table.shuffle`, MCMC, агентная модель | свои копии цикла сверху вниз | канон ядра; порядок при том же зерне прежний | тест: `RandomSampler` = прежний цикл |
| `KohonenNet`, канал TR 38.901 (`Tr38901Channel`) | `System.Random.Shuffle` (другая формула) | канон ядра: при том же зерне другой порядок эпох SOM и другие реализации канала | — |
| `CausalForest` | перемешивание сортировкой по случайному ключу (выборка половин и кандидатов-признаков) | `Random.Permutation`: при том же зерне другие деревья и оценки | — |
| `ml.split`, `table.split` | тестовых round(доля · n) (0,34 · 6 → 2); без перемешивания тестовая часть — первые строки | ⌈доля · n⌉ (0,34 · 6 → 3); без перемешивания тестовая — последние, как `train_test_split(shuffle=False)` | sklearn `train_test_split`: номера совпадают |
| `ObjectClassifierPipeline.TrainTest`, `ObjectRegressionPipeline.TrainTest` | каждый объект в обучение «монеткой» с вероятностью `trainPart` — размер частей случайный | `DataSplit.TrainTest(1 − trainPart)`: тестовых ровно ⌈(1 − trainPart) · n⌉, отчёт по другим объектам | sklearn `train_test_split` |
| `BankruptcyPredictor` (скользящий контроль) | свой стратифицированный k-fold: перемешанный класс раздаётся блокам по кругу | `DataSplit.StratifiedKFold` с перемешиванием: другие блоки и метрики `CrossValidated`; блоков больше, чем объектов в крупнейшем классе, — отказ, как в sklearn | sklearn `StratifiedKFold`: без перемешивания номера блоков совпадают |
| `QsarModel` (Q², RMSE скользящего контроля) | блоки по остатку `i mod k` (вперемешку) | блоки подряд, как `KFold(shuffle=False)`: другие Q² и RMSE при k < n (при k = n — прежние) | sklearn `KFold`: номера блоков совпадают |

### Классификаторы на каноне ядра: наивный Байес и логит (Н6, № 81)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `BayesianClassifier` (`ml.bayes`) | произведение плотностей без логарифмов: на 300 признаках апостериор 0,5/0,5 (все плотности ниже 1e-300 — «равномерное распределение»); СКО с делителем n − 1; `Save` — `NotImplementedException` | лог-апостериор канона ядра `MixtureModeling.Bayesian` с `GaussianDistND`; дисперсия с делителем n и сглаживание 1e-9·max Var, как `GaussianNB`; веса сохраняются (`Means`, `Stds`, `Priors`) | sklearn `GaussianNB`: апостериор до 1e-9 на 4 и 300 признаках |
| `LinearClassifierBinarry` (`ml.linear_cls`) | градиентный спуск по среднему отступу (скорость, эпохи, L1/L2 влияли на итог), веса не сериализовались | логистическая регрессия с L2: `BinaryLogit.Fit` с гребнем 1/C (метод Ньютона), `C`, `Coefficients`, `Probability`; `ml.linear_cls(x, y, c: …)`; прежние `lr`, `epochs` принимаются на своих местах, ни на что не влияют, и описание модели говорит «параметр … больше не действует»; свойства спуска — `[Obsolete]` | sklearn `LogisticRegression(C)`: коэффициенты до 1e-6, вероятности до 1e-8 при C = 1 и 0,1 |
| `BinaryLogit.Probability` | вероятность по коэффициентам считали заново `BankruptcyPredictor` и классификатор | одна функция ядра | — |

### Поиск соседей и SOM (Н6, № 80)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| Отбор k ближайших | две копии кучи (`KNNCl`, internal `KnnHeap`) | `AI.ML.Utils.MetricsTools.NearestNeighbors.TopK`: по возрастанию, при равенстве — меньший номер; `KNNCl`, `KNNReg`, `KnnMultyRegr`, `KNNCorR`, `NN` (`ml.nearest`) на нём; `KnnHeap` удалён (internal) | sklearn `KNeighborsClassifier(5, brute)`: метки и доли голосов совпадают на 25 точках |
| `KNNReg`, `KnnMultyRegr` (окно Надарая — Ватсона по k-му соседу) | h брался у последнего элемента неупорядоченной кучи — не у k-го соседа | h — расстояние до k-го соседа | — |
| `KohonenNet` (`ml.som`) | онлайновый k-средних: победитель притягивается, проигравшие отталкиваются, функции соседства нет; классификация по w·x + b; веса во внутренней нормировке | SOM на сетке Rows × Columns: гауссово соседство по сетке, η и σ убывают геометрически, эпохи по перемешанной выборке, победитель — ближайший вес; веса в исходных координатах; `bias`, `Mean`, `Std` — `[Obsolete]`; умолчания `Eta0` 0,5, `EtaFinal` 0,01 | свойство карты: цепочка 10 нейронов на отрезке упорядочена, ошибка квантования < 0,05 |
| `Clustering.BallTree`, `MetricsTools.BallTreeNode`, `KDTree` | три дерева поиска: первое — KD-дерево под именем шарового, использовал его только FastKMeans и выбрасывал результат; два других без вызовов (у шарового отсечение неверно с квадратом расстояния) | `[Obsolete]` (удаление — решение владельца) | — |
| k-means++ | свой выбор «рулеткой» | `RandomItemSelection.GetIndex` ядра (та же последовательность чисел ГСЧ) | — |

### Классическое ML по sklearn: k-средних, SVM, LDA (Н6)

| Место | Было | Стало | Эталон |
|---|---|---|---|
| `KMeans.Train` (`ml.kmeans`) | флаг остановки перезаписывала каждая точка (решала последняя); центры 2…k по D, а не D²; пустой кластер — NaN; инерция хуже Ллойда в 30 из 30 запусков (1755 против 971 по разведке) | k-means++ по D² (канон ядра `AI.Statistics.MixtureModeling.KMeansPlusPlus`, им же пользуется EM) и Ллойд до неподвижных меток; пустой кластер получает самую далёкую точку; новые `Inertia`, `Iterations` | sklearn `KMeans(algorithm="lloyd")`: лучший из 100 запусков даёт ту же инерцию (до 1e-10) и центры (до 1e-9) на двух выборках |
| `KMeans.OnlineTuning` | c ← c + lr·x | c ← c + lr·(x − c) | — |
| `FastKMeans` (`ml.fast_kmeans`) | одна итерация, дерево шаров не использовалось | `[Obsolete]`-адаптер над `KMeans`; `ml.fast_kmeans` = `ml.kmeans` | — |
| `ml.svm`, `SVMBinary` | линейный классификатор с градиентным спуском по нескольким «опорным» точкам эпохи (параметры `lr`, `epochs`), только два класса | `SupportVectorClassifier`: двойственная задача, SMO с выбором пары по второму порядку (LIBSVM WSS3), ядра linear/RBF/poly, «один против одного»; `ml.svm(x, y, c, lr, epochs, kernel, gamma, degree, coef0)`: прежние `lr`, `epochs` на своих местах, ни на что не влияют, описание модели предупреждает об этом; `SVMBinary` — `[Obsolete]`-адаптер (линейное ядро) | sklearn `SVC(tol=1e-8)`: γ="scale" до 1e-12, число опорных векторов и предсказания совпадают, решающая функция — до 2e-5 |
| `BankruptcyPredictor` (вид SVM) | `SVMBinary` со спуском (200 эпох) | `SupportVectorClassifier` с линейным ядром | тесты Economics без изменений |
| LDA Фишера | не было | `LinearDiscriminant` и `ml.lda` | sklearn `LinearDiscriminantAnalysis(solver="lsqr")`: коэффициенты и свободные члены до 1e-10, вероятности до 1e-12 |

### Обучение V2 по соглашениям PyTorch: оптимизаторы, GELU, планировщики, один цикл (Н1, Н5)

Сверка с PyTorch 2.10 на тех же входах — `Tests/NNW.V2.Tests/TorchTrainingGoldenTests` (эталон
`Tools/MathGolden/export_torch_training_golden.py`): траектории за 10 шагов совпадают до 2e-5 (float32), графики шага до 1e-7,
GELU и производная до 1e-6.

| Место | Было | Стало |
|---|---|---|
| `Adam(amsGrad: true)` | максимум v̂ без поправки bc₂: шаг на старте ≈30 раз больше, расхождение 1,53 уже на 1-м шаге | max(v)/bc₂, как `torch.optim.Adam(amsgrad=True)` |
| `AdamVariant.NAdam` | упрощённая формула без расписания импульса (0,04 на 1-м шаге) | `torch.optim.NAdam`: μ_t = β₁(1 − ½·0,96^(tψ)), ψ = `MomentumDecay` = 4e-3 |
| `AdamVariant.RAdam` | порог ρ_t > 4, знаменатель √(v/bc₂) + ε (0,07 с 5-го шага) | ρ_t > 5 и √bc₂/(√v + ε), как `torch.optim.RAdam` |
| `SGD(momentum, dampening > 0)` | множитель (1 − τ) уже на первом шаге (0,036) | первый шаг кладёт в буфер сам градиент |
| `GELU`, `TensorOps.Gelu` | только tanh-приближение (6,9e-5 по выходу, 2,8e-4 по производной против `F.gelu`) | точная формула через erf ядра (умолчание PyTorch); приближение — `new GELU("tanh")`, `TensorOps.GeluTanh`, `OpCode.GeluTanh`. На GPU зарегистрировано только приближение (ядро прежнее): точная GELU на CUDA бросает исключение, а не считает другое |
| `Linear.ForwardGelu` | GELU (на деле приближение) | явно tanh-приближение (слитое ядро GPU считает его) |
| Все `LRScheduler` | конструктор не делал начального шага: первый `Step()` давал эпоху 0, шаг отставал на эпоху | как PyTorch: конструктор ставит эпоху 0, `Step()` — следующая |
| `CosineAnnealingLR` после T_max | держал EtaMin | косинус продолжается (замкнутая форма PyTorch) |
| `OneCycleLR` | линейный разгон, пик на шаге pct·total | косинус в обеих фазах, пик на шаге pct·total − 1, старт max/div (импульс не циклится — у оптимизаторов V2 нет общего параметра импульса) |
| `SequentialLR` | подмотка подпланировщика шагами | на вехе следующий начинает с эпохи 0 (`scheduler.step(0)`) |
| `ReduceLROnPlateau` | абсолютный порог, уменьшение при bad ≥ patience | относительный порог по умолчанию (`RelativeThreshold`, threshold_mode="rel"), уменьшение при bad > patience |
| `TransformerEncoderLayer`/`DecoderLayer` (FFN) | два dropout подряд: в `FeedForward` и `Dropout2` слоя | один, как `_ff_block` PyTorch (`FeedForward.DropOut` больше не применяется) |
| `Trainer`, хвост накопления градиента | шаг по неполному накоплению с градиентом, заниженным в GradAccumSteps/microStep раз | градиент приведён к полному накоплению (`GradUtils.ScaleGrad`) |
| `Trainer.StepSchedulerEachBatch` | — | новый: шаг планировщика после каждого шага оптимизатора (OneCycle); по умолчанию — в конце эпохи, как PyTorch |
| `nn.fit` | свой цикл обучения | цикл `V2.Train.Trainer`; новые `schedule: "onecycle"` и `net.lr_history()`; `history()` — среднее по пачкам во float (совпадает с прежним до 1e-7) |

Не изменено (вопрос владельцу): умолчания трансформера `activation = "gelu"`, `normFirst = true`, `batchFirst = true` против
PyTorch (`relu`, `False`, `False`) — смена `batchFirst` переставила бы оси входа у всех вызовов.

### Тензоры: NDTensor удалён, один мост ядро ↔ V2, тип `tensor` скрипта — V2 (Н2, Н3)

Решение владельца Н2: два мира — `Vector`/`Matrix` (double, ядро и скрипт) и `V2.Tensor` (нейросети), мост один и
объявлен в самом `V2.Tensor`. Н3: `NDTensor` удалён (согласие владельца; потребителей не было, конструктор ранга 1,
индексатор и `==` были сломаны).

| Место | Было | Стало |
|---|---|---|
| `AI.DataStructs.Algebraic.NDTensor`, `DataStreamExtensions.ReadNDTensor(s)`, `KeyWords.NDTensor` | публичные | удалены; данные с ключом `ndt` больше не читаются |
| мост `Vector`/`Matrix` → `V2.Tensor` | публичного не было, 4 самодельных в src и тестах | неявные `Tensor(Vector)`, `Tensor(Matrix)` → Float64 без потери точности; обратно — неявные `Vector(Tensor)`, `Matrix(Tensor)` из Float32/Float64 ранга 1 и 2; в float32 для сети — явные `Tensor.FromVector/FromMatrix(…, DType.Float32)` |
| тип `tensor` AI-скрипта | `NDTensor` (ни одна функция его не принимала) | `V2.Tensor`: AI.Script.Nn регистрирует тип (`Marshaller.RegisterTensorType`), значение языка — `ScriptValue.Tensor` |
| `nn.fit/predict/proba/score` | свои переводы матрицы и вектора во float | мост `Tensor.FromMatrix/FromVector` — результат тот же (те же округления до float) |

Копия при переводе неизбежна: хранилище тензора — собственный байтовый буфер, а `Vector` — список; общий буфер с
`Matrix` дал бы скрытое изменение матрицы шагом оптимизатора. Храповик `TensorBridgeRatchetTests`: в src самодельных мостов
нет; в Demo и Tests остались окна временных рядов и сетки графиков (34 приведения, только уменьшаются).

### Геометрия: одна реализация на `Vector3`, допуски относительно масштаба (Д13, Д14)

Каждый алгоритм старого слоя AI.Geometry написан один раз на `Vector3`; перегрузки на `Vector` (2D или 3D) — мосты с проверкой
размерности. Допуски — одна политика `Eps`: `Default` (1e-10) для совпадения точек и параметров, `Roundoff` (1e-14) для
вырожденности определителей, оба относительно масштаба входа (`Eps.IsNegligible`, `Eps.IsDegenerate`); абсолютные
`Eps.IsZero` и `Eps.Sign` — `[Obsolete]`. Луч — точки O + t·D при t ≥ 0. Удалены дубли коллизий `ObbObbIntersection` и
`SphereSphereIntersection` (Д14, согласие владельца; замена — `CollisionDispatcher` на `BoxShape`/`SphereShape`).

| Место | Вход | Было | Стало |
|---|---|---|---|
| `SegmentSegmentIntersection.Intersect` | отрезки (0,0)–(s,s) и (0,s)–(s,0), s = 1e-6 | null | (5e-7, 5e-7) |
| то же | (0,0)–(1,0) и (0,−1e-11)–(1,1e-11) | null («параллельны») | (0,5; 0) |
| `RayTriangleIntersection` | треугольник со стороной 1e-6, луч в середину | null | t = 1 |
| `PlanePlaneIntersection` | x = 0 и y = 0, нормали длины 1e-3 | null | ось z |
| `ThreePlanesIntersection` | x = 1, y = 2, z = 3, нормали 1e-4 | null | (1, 2, 3) |
| `Orientation2D.Orient` | (0,0), (s,0), (0,s), s = 1e-6 и 1e-8 | 0 | +1 (`[Obsolete]`-адаптер над `RobustPredicates.Orient2D`) |
| `LineLine.ClosestPoints` | прямые (5,0,0)+t(1e-6,0,0) и (0,7,1)+s(0,1e-6,0) | (5, 0, 0) — «параллельны» (порог 1e-20) | (0, 0, 0) |
| `RayAabbIntersection` | [0,1]³, луч из (−1, 0, 0,5) вдоль +x (в плоскости грани); то же при y = 1 | (NaN, 2); (1, NaN) | (1, 2) |
| `RayTriangle/Sphere/Plane/Aabb/ObbIntersection` | объект позади начала луча | t = −1; (−6, −4); −5; (−5, −4); (−5, −4) | null |
| `RaySphere/Aabb/ObbIntersection` | начало внутри | вход отрицательный | вход 0 (часть луча внутри тела) |
| `ConicSection.Sample` | парабола y = x² (C = 0) | y = +∞ во всех точках | (x, x²) |
| то же | гипербола x² − y² = 1 | точка (0, 0) не на кривой, одна ветвь | только точки кривой, обе ветви |
| `ConicSection.Classify` | окружность r = 1e-7; эллипс 2e4 × 1e4 | Degenerate; Degenerate | Circle; Ellipse |
| `Quaternion.FromAxisAngle(Vector, …)` | ось (0, 0, 0), угол 0,7 | (0,939; NaN, NaN, NaN) | единичный, как перегрузка `Vector3` |
| `PointSegment.ClosestPoint/Distance` | точка (1,1), отрезок (0,0)–(0,0) | (NaN, NaN), NaN | (0, 0), √2 |
| `AnalyticGeometryFunctions.VectorRotate` | (1, 0) на +π/2 | (0, −1) — по часовой | (0, 1) — против часовой, как `Affine2D.Rotation` |
| угол между векторами (`AngleVect`, `Vector3.AngleTo`) | угол 1e-9 | 0 (арккосинус) | 1e-9: канон `AnalyticGeometryFunctions.AngleRadians` (формула Кахана = atan2(\|a×b\|, a·b)), `Vector3.AngleRadians/AngleDegrees`; прежние имена — `[Obsolete]` |
| `EulerAngles.FromMatrix` | yaw 3, pitch 1,57, roll 0,2 | матрица восстанавливается с ошибкой 1,6e-4 (порог 0,99999) | до 1e-14 |
| `LineFit.Tls`, `LineFit.Ransac`, `Affine2D.Inverse` | абсолютные пороги 1e-15 | — | относительно масштаба (`Eps.IsDegenerate`) |
| `PointSegment`, `PointTriangle` (`Vector`) | точки размерности больше 3 | считались | `ArgumentException` (размерность 2 или 3) |

Сведено (копий было → стало): ближайшая точка треугольника 4 → 1 (`PointTriangle.Weights`; `ClosestInTriangle` — `[Obsolete]`,
GJK и EPA берут канон), отрезок–отрезок 2 → 1 (капсулы), точка–отрезок 3 → 1, луч–коробка 3 → 1 (OBB, дерево AABB),
предикат ориентации — 4 обёртки и встроенные псевдоскаляры на `RobustPredicates.Orient2D`, угол между векторами 4 → 1,
скалярное произведение `Vector` 5 → 1 (`Vector.Dot` без копий в массив; `AnalyticGeometryFunctions.Dot` — `[Obsolete]`;
`vec.dot`, экземплярный `Dot`, Pde), матрица 3×3 на вектор 5 → 1 (`Vector3.Transform`: `InertiaTensor.Apply`, Chem
`StructureAlignment`, `SymmetryOperation`, Microwave — на `Quaternion.Rotate`), перпендикуляр и базис 5 → 1
(`Vector3.OrthonormalBasis`), векторное и скалярное на кортежах Earth → `Vector3`.

Перенесено в AI.Geometry (Д14): наложение Кабша (`Fitting.RigidAlignment.Kabsch` → `RigidTransform`, `Rmsd`, `Centroid`),
двугранный угол (`Vector3.DihedralRadians`), сферические координаты (`Transforms.SphericalCoordinates`: `FromZenithAzimuth` —
зенит от +Z, `FromLatitudeLongitude` — широта от плоскости XY, обратные и орты θ̂/φ̂), параметр прямой на плоскости
(`LinePlaneIntersection.Parameter`) и отражение (`Vector3.ReflectAcross`). Chem `StructureAlignment`,
`MolecularStructure.Torsion`, Earth `SphericalGeometry`, Microwave `Spherical`/`RayTracingScene` — фасады над каноном (без
своей формулы); углы азимута и места в трассировке теперь через atan2 по двум координатам (совпадают до округления).
`Vector3.AngleTo` (градусы) — `[Obsolete]`, вместо него `AngleDegrees`.

## 2026-12-02

### NWaves: удалены перенесённые и неиспользуемые части (М7, М8)

Из вставленного кода NWaves (`src/AI.DSP/BackEnds/DSP/NWaves`) удалены 140 из 153 файлов (−18 846 строк): всё, что перенесено в каноны
волны 5 (БПФ, окна, свёртки, ДКП, Гильберт, STFT, Савицкий — Голей, ресемплер, БИХ-дизайн и исполнители фильтров, полиномы
передаточных функций), и всё, чем никто не пользовался. Удалено 134 публичных типа (по решению М7 — без периода `[Obsolete]`).

Остались живые части (13 файлов и lic.txt, 13 типов): чтение и запись WAV для `audio.*` (`WaveFile`, `WaveFormat`, `Channels`,
`IAudioContainer`, `DiscreteSignal`, `DiscreteSignalExtensions`), дизайн КИХ для `FiltersDecomp` (`DesignFilter` — только
`FirWin*` и `FirEquiripple*`, `Remez`, `Window`, `WindowExtensions`, `WindowTypes`) и их помощники (`Guard`,
`MemoryOperationExtensions`). Запись NWaves в THIRD-PARTY-NOTICES сохранена — код в поставке есть.

| Место | Было | Стало |
|---|---|---|
| `ExDSP.Decimation` | `Operation.Decimate` NWaves: задержка ФНЧ не скомпенсирована, выход длиннее на хвост фильтра, частотой дискретизации передавалась длина вектора | `[Obsolete]`-адаптер над `ResamplerDesign.Standard(n, 1, 0,4)`: задержка скомпенсирована, длина ⌊N/n⌋, тон выше новой частоты Найквиста подавлен (< 1e-3) |
| `DesignFilter` | также `Fir(…)` частотной выборкой, `FirLpToHp` и др., `DesignFilter.Iir/Sos` | удалены (БИХ — `AI.DSP.IIR.IirDesign`) |
| `KaiserFir`, `MultipathChannel` | sinc из NWaves `MathUtilsDSP` и закрытая копия в Microwave | новый `SpecialFunctions.Sinc` в ядре (как `numpy.sinc`) |

Удалённые публичные типы:

- `NWaves.Audio`: `ByteConverter`
- `NWaves.Audio.Interfaces`: `IAudioPlayer`, `IAudioRecorder`
- `NWaves.Audio.Mci`: `Mci`, `MciAudioPlayer`, `MciAudioRecorder`
- `NWaves.Filters`: `CombFeedbackFilter`, `CombFeedforwardFilter`, `DcRemovalFilter`, `DeEmphasisFilter`, `HilbertFilter`, `MedianFilter`, `MovingAverageFilter`, `MovingAverageRecursiveFilter`, `PreEmphasisFilter`, `RastaFilter`, `SavitzkyGolayFilter`, `ThiranFilter`, `WienerFilter`
- `NWaves.Filters.Adaptive`: `AdaptiveFilter`, `LmfFilter`, `LmsFilter`, `NlmfFilter`, `NlmsFilter`, `RlsFilter`, `SignLmsFilter`, `VariableStepLmsFilter`
- `NWaves.Filters.Base`: `FilterChain`, `FilterExtensions`, `FilteringMethod`, `FirFilter`, `IFilter`, `IMixable`, `IOnlineFilter`, `IirFilter`, `LtiFilter`, `OverlapAddFilter`, `StateSpace`, `StereoFilter`, `TransferFunction`, `ZiFilter`
- `NWaves.Filters.Base64`: `FirFilter64`, `IFilter64`, `IOnlineFilter64`, `IirFilter64`, `ZiFilter64`
- `NWaves.Filters.Bessel`: `BandPassFilter`, `BandStopFilter`, `HighPassFilter`, `LowPassFilter`, `PrototypeBessel`
- `NWaves.Filters.BiQuad`: `AllPassFilter`, `BandPassFilter`, `BiQuadFilter`, `HighPassFilter`, `HighShelfFilter`, `LowPassFilter`, `LowShelfFilter`, `NotchFilter`, `PeakFilter`
- `NWaves.Filters.Butterworth`: `BandPassFilter`, `BandStopFilter`, `HighPassFilter`, `LowPassFilter`, `PrototypeButterworth`
- `NWaves.Filters.ChebyshevI`: `BandPassFilter`, `BandStopFilter`, `HighPassFilter`, `LowPassFilter`, `PrototypeChebyshevI`
- `NWaves.Filters.ChebyshevII`: `BandPassFilter`, `BandStopFilter`, `HighPassFilter`, `LowPassFilter`, `PrototypeChebyshevII`
- `NWaves.Filters.Elliptic`: `BandPassFilter`, `BandStopFilter`, `HighPassFilter`, `LowPassFilter`, `PrototypeElliptic`
- `NWaves.Filters.Fda`: `FilterBanks`, `VtlnWarper`
- `NWaves.Filters.OnePole`: `HighPassFilter`, `LowPassFilter`, `OnePoleFilter`
- `NWaves.Filters.Polyphase`: `PolyphaseSystem`
- `NWaves.Operations`: `EnvelopeFollower`, `GriffinLimReconstructor`, `HarmonicPercussiveSeparator`, `HpsMasking`, `Modulator`, `Operation`, `Resampler`, `SpectralSubtractor`
- `NWaves.Operations.Convolution`: `ComplexConvolver`, `Convolver`, `OlaBlockConvolver`, `OlaBlockConvolver64`, `OlsBlockConvolver`, `OlsBlockConvolver64`
- `NWaves.Operations.Tsm`: `PhaseLockingVocoder`, `PhaseVocoder`, `TsmAlgorithm`, `Wsola`
- `NWaves.Signals`: `ComplexDiscreteSignal`, `ComplexDiscreteSignalExtensions`
- `NWaves.Transforms`: `CepstralTransform`, `Dct1`, `Dct2`, `Dct3`, `Dct4`, `FastDct2`, `FastDct3`, `FastDct4`, `FastMdct`, `Fft`, `Fft64`, `Goertzel`, `HartleyTransform`, `HilbertTransform`, `IDct`, `MagnitudePhaseList`, `Mdct`, `MellinTransform`, `RealFft`, `RealFft64`, `Stft`
- `NWaves.Transforms.Wavelets`: `Fwt`, `Wavelet`, `WaveletFamily`
- `NWaves.Utils`: `Lpc`, `MathUtilsDSP`, `MatrixNWaves`, `Scale`

### ARIMA и экспоненциальное сглаживание — в AI.Econometrics (Д5)

Модели перенесены из AI.Economics в AI.Econometrics: `ArimaModel` и `ExponentialSmoothingModel` возвращают
`ForecastEstimate`; понятия модели `ArimaOrder` и `SeasonalityType` теперь в пространстве `AI.Econometrics`.
`Economics.Forecasting.Arima` и `ExponentialSmoothing` — фасады, собирающие `ForecastResult` (с толкованием) из результата
канона; результаты прогнозов не меняются.

| Место | Было | Стало |
|---|---|---|
| `AI.Economics.Forecasting.ArimaOrder` | порядок модели | `[Obsolete]`-адаптер без логики с неявным преобразованием в `AI.Econometrics.ArimaOrder`; `Arima.Fit` принимает оба |
| `AI.Economics.Forecasting.SeasonalityType` | вид сезонности | `[Obsolete]`, значения совпадают с `AI.Econometrics.SeasonalityType`; у `ExponentialSmoothing.Fit` есть `[Obsolete]`-перегрузка со старым типом |
| `Arima.Order` | тип `AI.Economics.Forecasting.ArimaOrder` | тип `AI.Econometrics.ArimaOrder` |
| `Arima.DifferencesByKpss` (internal) | в Economics | `ArimaModel.DifferencesByKpss`, открыт |
| в одном файле `using AI.Economics.Forecasting;` и `using AI.Econometrics;` | — | имя `ArimaOrder` неоднозначно (CS0104): укажите псевдоним `using ArimaOrder = AI.Econometrics.ArimaOrder;` |

### Регрессия Кокса и STL — в AI.Econometrics (Д5)

Счёт регрессии Кокса (частичное правдоподобие, Бреслоу, Ньютон с ограничением шага, базовый риск, индекс Харрелла) и
разложения STL перенесён из AI.Economics в AI.Econometrics: `CoxRegression.Fit` → `CoxFit`, `Stl.Decompose` →
`StlComponents`. `Economics.Survival.CoxProportionalHazards` и `Economics.Forecasting.StlDecomposition` остались слоем
записей клиентов, таблицы коэффициентов и толкований и считают через Econometrics; результаты не меняются (Кокс — statsmodels
`PHReg(ties="breslow")` до 1e-12).

### Анализ доживания и мощность — в ядре (Д5)

Каплан — Мейер (интервал Гринвуда в лог-лог шкале), лог-ранговый критерий и размер выборки / минимальный обнаруживаемый
эффект перенесены из AI.Economics в ядро: `AI.Statistics.SurvivalAnalysis` (`KaplanMeier` → `KaplanMeierCurve`, `LogRank`)
и `AI.Statistics.PowerAnalysis`. Классы Economics (`Survival.KaplanMeier`, `Experiments.ExperimentDesign`) остались слоем
наблюдений клиентов, трафика и толкований и считают через ядро; результаты не меняются (сверка: КМ — numpy и
`scipy.stats.ecdf` до 1e-14, лог-ранг — `scipy.stats.logrank` до 1e-12). Новое: `KaplanMeier.Curve` — кривая в виде
результата ядра.

### Изменение размера изображений: полифазный ресемплер (Р12)

Один путь ресайза — `AI.ComputerVision.ImageResize` (матрица, тензор, `SKBitmap`) на новом `AI.DSP.Multirate.PolyphaseResize`:
по строкам и столбцам `PolyphaseResampler` с коэффициентом P/Q, ФНЧ Кайзера как `scipy.signal.resample_poly` (срез 1/max(P, Q),
β = 5, полуширина 4 периода), ветви нормированы на единичную сумму; центры пикселей как у PIL, край — отражение. Увеличение — тем
же ресемплером: от PIL BICUBIC и LANCZOS отличается не больше чем на 1,1 уровня внутри изображения (у краёв до 3,3). На него
переведены `cv.resize`, `cv.load`/`cv.image` с размером, `ImageMatrixConverter.LoadAsMatrix`, `BmpResizeW/H/M`,
`CVExtension.ToMatrix/ToTensor` с размером, `CompImg`, `ImgOnnxExtractor`, `CustomFilter`, `FilterEE`.

| Место | Вход | Было (Skia Mitchell) | Стало |
|---|---|---|---|
| `cv.resize` и все пути CV | полосы 2 px 14/241, 63 → 21 | 14 и 241 — муар (PIL: 120,5…134,5 бикубикой) | 127,3…127,7; первые три отсчёта — отражённая за краем полоса (77,8; 143,0; 123,3) |
| `cv.resize` | рампа −95…+157, 64 → 32 | проход через байт: значения ниже 0 обрезаны (потеря до 95,3) | без округления: −61, −53, … = 8m − 93 |
| то же | однотонное изображение, любой размер | — | остаётся однотонным до 1e-9 |
| `SKBitmap`-пути (`BmpResize*`, фильтры) | — | Mitchell без сглаживания при уменьшении | ресемплер по каналам RGBA, округление до байта только в конце |

### ДКП: одна реализация (этап 4)

Новая единственная реализация — `AI.SignalProcessing.Dct` в ядре: ДКП-II (`Forward`, norm=None и ortho), обратное
(`Inverse`, как `scipy.fft.idct`), ДКП-III (`ForwardType3`); любая длина за O(n log n) через одно ДПФ; сверка со scipy до
1e-12 при n = 1…1009. `AI.DSP.DCT` и `DCT2NWaveWrapper` — `[Obsolete]`-адаптеры.

| Место | Вход | Было | Стало |
|---|---|---|---|
| `DCT.InversDCTNorm` | 8 отсчётов | умножение на ту же матрицу, что прямое: сигнал не восстанавливался (отн. ошибка 0,34) | обратное ортонормированное ДКП, восстановление точное |
| `DCT2NWaveWrapper` | любой вход | float (ошибка до 3e-7) | double, = scipy до 1e-12 |
| `DCT2NWaveWrapper` | n ≠ 2^k | матричный счёт O(n²) | O(n log n) |

### Гильберт и спектральные оценки: одна реализация (этап 4)

Новая единственная реализация — `AI.SignalProcessing.Spectral` в ядре: `Analytic` / `Hilbert` (как `scipy.signal.hilbert`),
`Spectrogram`, `Welch`, `Stft` (как `scipy.signal.spectrogram`, `welch`, `stft`; сверка до 1e-12) и окно Тьюки
(`WindowFunctions.Tukey`). `FastHilbert.ConjugateToTheHilbert`, `GetAnalSig`, `FFT.TimeFrTransform*` — `[Obsolete]`;
`Welch.WelchRun` — адаптер над `Spectral.Welch` (прежняя величина: сырое среднее |X|², полный спектр).

| Место | Вход | Было | Стало |
|---|---|---|---|
| `FastHilbert` (`ConjugateToTheHilbert`, `GetAnalSig`, `Envelope`, `Phase`, `Frequency`, `dsp.envelope` через AM) | n = 1000 (не 2^k) | преобразование дополненного до 1024 сигнала (отн. ошибка 0,34 по разведке; на синусе 0,0517·n — 0,028) | честная длина, = scipy `hilbert` до 1e-12; DC и Найквист с весом 1 |
| `dsp.spectrogram` | — | модуль ДПФ / (n/2), Блэкман без перекрытия, строки — частоты (описание говорило обратное) | плотность мощности как scipy `spectrogram`: Тьюки 0,25, перекрытие 1/8, вычитание среднего; строки — частоты, столбцы — кадры; новые параметры `fs`, `overlap` |
| `dsp.welch` | синусы 12 и 31 Гц, fs = 100, окно 128 | сырое \|X\|², без удвоения и шкалы | плотность как scipy `welch`: пик 0,36048 на 11,72 Гц (= scipy) |

### Свёртка изображений: честная свёртка и край-отражение (Р9)

Двумерная фильтрация CV идёт через `AI.SignalProcessing.Convolver`. Новые `ImgFilters.Convolve` (ядро переворачивается, как
`scipy.ndimage.convolve`) и `ImgFilters.Correlate` (как `scipy.ndimage.correlate`), режим края — параметр, по умолчанию
reflect. `ImgFilters.SpatialFilter` (это была корреляция) — `[Obsolete]`-адаптер с прежним поведением (нули за краем);
`ConvolutionUInt16.Conv16Gray` — `[Obsolete]`-адаптер.

| Место | Вход | Было | Стало |
|---|---|---|---|
| `cv.filter` | импульс 5×5, ядро 1…9 | корреляция: ядро перевёрнутым (9 в левом верхнем углу отклика) | свёртка: ядро на месте (1 слева сверху), = scipy `ndimage.convolve` |
| `cv.filter` | рампа 3×4, ядро 1…9, угол [0, 0] | 29 (нули за краем) | 81 (reflect, как scipy); прежнее — `edge: "constant"` |
| `cv.smooth`, `cv.sharpen`, `cv.sobel`, `cv.blur`, фильтры `CustomFilter` (Smoothing, Sharpness, GaussianBlurFilter, HLine, WLine, Sobel) | край изображения | за краем нули: однотонная картинка темнела у краёв, Собель давал ложный контур по рамке | отражение (reflect): однотонная картинка остаётся однотонной, рамки нет |
| `ConvolutionUInt16.Conv16Gray` | ядро k×k | корреляция, сдвинутая на (k − 1, k − 1) | свёртка с центром на пикселе, нули за краем |

### Свёртка и корреляция 1D: одна реализация (Р9)

Новая единственная реализация — `AI.SignalProcessing.Convolver` в ядре: `Convolve` / `Correlate` (как `scipy.signal`,
режимы full / same / valid, вещественные и комплексные с сопряжением), `ConvolveCircular`, двумерные `Convolve2D` /
`Correlate2D` с режимами края scipy.ndimage (по умолчанию reflect; mirror, nearest, constant, wrap) и `ConvolveSeparable`.
Метод выбирается сам: маленькие ядра — прямой счёт с `Vector<T>`, большие — через ДПФ. `AI.Convolution`,
`AI.Correlation`, `FastConv` — `[Obsolete]`-адаптеры; `FIRFilter`, `FiltersDecomp`, `dsp.convolve`, `dsp.correlate` — на канон.

| Место | Было | Стало |
|---|---|---|
| `Convolution.DirectConvolution` (и `FIRFilter` с `Simple`) | выход сдвинут на отсчёт, последний потерян (отн. ошибка 1,0) | = scipy `convolve` до 1e-11 |
| `Convolution.DirectConvolution(ComplexVector)` | не свёртка (отн. 1,08) | свёртка комплексных последовательностей |
| `Correlation.CrossCorrelation`, `FastConv.FastNormCrossCorrelation` | сдвиг на 1 лаг | лаги −(m − 1)…n − 1, как numpy `correlate` |
| `Correlation.CrossCorrelation(ComplexVector)` | без сопряжения; «нормированная» \|r\| до 1,43 | с сопряжением второго, \|r\| ≤ 1 |
| `FastConv.SectionalConvolution` (и `FIRFilter` с `Sectional`/`Sectional4`) | перекрытие M/2 вместо M − 1: неверные длина и значения | полная свёртка, длина n + m − 1 |
| `dsp.correlate` | лаги в обратном порядке (Correlate(b, a)) | порядок numpy `correlate(a, b)` (сигналы по-прежнему центрируются) |

### БПФ: одна реализация честной длины (М1, М6)

Новая единственная реализация ДПФ — `AI.SignalProcessing.Fourier` в ядре (соглашения numpy.fft, сверка до 1e-13 на
длинах 1…2310, в том числе 1009 и 2·3·5·7·11): смешанное основание 2/3/4/5 и простые до 31, Блюстейн для больших простых
множителей, кэш планов, вещественный путь (`ForwardRealHalf` / `InverseRealHalf` как rfft / irfft), два вещественных
сигнала одним ДПФ (`ForwardRealPair`), пакет (`ForwardRealBatch`), двумерное (`Forward2D`, `Transform2D`), generic
`Transform<T>` для double и float. `AI.DSP.DSPCore.FFT` — `[Obsolete]`-адаптер; на канон переведены Уэлч, спектрограмма,
FastConv, кепстр, фильтры `Filters.*`, Гильберт, вейвлет, `Channel`, `Signal1D`, `OptimalFilter`, `ComplexMatrix`,
CV `FFT2D` (CPU), `AdvancedSolver.Fourier` (было ДПФ O(N²)), спектр графиков.

| Место | Вход | Было | Стало |
|---|---|---|---|
| `FFT` (все методы), `dsp.fft` | длина n ≠ 2^k | ДПФ сигнала, молча дополненного нулями до 2^k (n = 1000 → 1024 точки) | ДПФ длины n; синус амплитуды 1 в `dsp.fft` при n = 1000: 0,75 → 1 |
| `FFT.CalcIFFT`, `CalcIFFTReal` | n = 1000 | масштаб ×1,024 (деление на длину до дополнения) | точное обратное |
| `Welch.WelchRun`, `dsp.welch` | окно не степени двойки | исключение | спектр по окну этой длины |
| `Filters.FilterLow/High/Band…`, `dsp.lowpass` и др. | N = 3000, срез 500 Гц | фактический срез 366 Гц (ось по N, БПФ по 4096) | 500 Гц |
| `Filters.Filter(Vector, ComplexVector)` (через него `FilterLowButterworthCFH`) | комплексная АЧХ | вторая половина маски — зеркало без сопряжения, со сдвигом индекса | сопряжённое зеркало: выход вещественного сигнала вещественный |
| `ComplexMatrix.MatrixFFT` / `MatrixIFFT` | матрица 3×5 | транспонированный спектр 5×3, неверен при n ≠ 2^k; обратное без сопряжения выхода | спектр как numpy `fft2`, размер 3×5 |
| CV `FFT2D` (CPU), `cv.spectrum/lowpass/highpass` | изображение не 2^k | дополнение нулями до 2^k, тёмные края после фильтра (88 против 131) | спектр размера изображения; путь CUDA — тоже без дополнения (cuFFT принимает любой размер) |
| `ChartView.AddSpectrum`, `FormChart.AddSpectrum` (расчёт перенесён в `AI.DSP.Analyse.AmplitudeSpectrum`, Д22) | синус 64 Гц амплитуды 1, fs = 1000, n = 1000 | пик на 64,0626 Гц высотой 0,538 (шаг ÷n вместо ÷(n − 1), без поправки на усиление окна) | 64 Гц, высота 1 |
| `AIDSPSettings.FFTCore` | присваивание | ядро подменялось | `NotSupportedException`: ДПФ одно, подменённое ядро молча обходилось бы |
| `PerentWavelet.fur` | — | поле | `[Obsolete]`-свойство; длина — новое свойство `Length` |

### Окна: одна реализация, периодические для спектра (М2)

Новая единственная реализация — `AI.SignalProcessing.WindowFunctions` в ядре (формулы scipy.signal.windows, сверка до
1e-14): Ханн, Хэмминг («оптимальный» α = 0,53836 и `GeneralHamming`), Блэкман, плоская вершина, треугольное, Гаусс,
Кайзер, Кайзер — Бессель производное, Бартлетт — Ханн, Ланцош, степень синуса; у всех параметр `periodic`. Функция I₀
перенесена в ядро: `SpecialFunctions.BesselI0`. `WindowForFFT`, `KaiserFir.Window`, `KaiserFir.BesselI0` — адаптеры с
`[Obsolete]`; NWaves `Window` и встроенный Блэкман `AdvancedSolver.Fourier` берут окна из ядра.

| Место | Вход | Было | Стало |
|---|---|---|---|
| NWaves `Window.Hamming` (и `WindowTypes.Hamming` в `FiltersDecomp.FIRSincImpulseResponse`, `Stft`) | n = 64 | 0,54 / 0,46 | 0,53836 / 0,46164, как `WindowForFFT` (разница до 3,3e-3) |
| NWaves `Window.Gaussian` | n = 8 | несимметрично: w[0] = 0,0439, w[7] = 0,0039 (центр 3, σ = 1,2) | симметрично: оба 0,0439 (центр 3,5, σ = 0,2·(n − 1) = 1,4) |
| NWaves `Window.Triangular` | n = 9 | w[0] = 0,111 | 0,2, как scipy `triang` |
| NWaves `Window.Flattop` | n = 64 | коэффициенты округлены до 3 знаков | коэффициенты scipy `flattop` (разница до 2e-3) |
| NWaves `Window` (Hann, Hamming, Blackman, Kaiser, Lanczos, BartlettHann) | n = 1 | NaN | 1 |
| NWaves `Window.Kbd` | нечётная длина | средний отсчёт не нормирован (сырая сумма I₀) | `ArgumentException`: окно определено только для чётной длины |
| `dsp.welch`, `dsp.spectrogram` (`FFT.TimeFrTransformHalf`), `Kepstr.WelchFKT`, `GetSpectrEnerge`, спектр в графиках (`AddSpectrum`, `SpectrumWelchAnalyser`) | окно Ханна 256 | симметричное: сумма 127,5, w[128] = 0,99996 | периодическое: сумма 128, w[128] = 1 (как scipy `welch`/`spectrogram`); Блэкман 1024: сумма 429,66 → 430,08 |
| `dsp.window` | — | hann, hamming, blackman, rect; только симметричные | ещё flattop, triangular, bartlett_hann, lanczos; параметр `periodic` (по умолчанию симметричное, как раньше) |

## 2026-12-01

### AI.DSP опирается только на ядро (М12)

Результаты функций не меняются; меняется, из какой сборки берутся типы (полные имена прежние):

| Тип | Было | Стало |
|---|---|---|
| `AI.DSP.Analyse.WelchFormantFinder` | AI.DSP | AI.SignalLabs (ссылается на AI.KNN) |
| `AI.MathUtils.SpecialFunction.EllipticFunctions` | AI.ClassicMath | ядро AI |
| `ActivationFunctions.Threshold` (AI.ML) | своя реализация | вызывает новую `FunctionsForEachElements.Heaviside` ядра; AI.DSP берёт её напрямую |
| AI.DSP | ссылки на AI.ML и AI.KNN (и транзитивно ClassicMath) | одна ссылка — AI; проекты, бравшие типы AI.ML через AI.DSP, подключают AI.ML сами |

### Статистика рядов в ядре: АКФ, скользящее и экспоненциальное среднее (Д6)

Новые единственные реализации: `Statistic.Autocorrelation` / `AutocorrelationAt` (как statsmodels `acf`, adjusted=False),
`Statistic.MovingAverage` (как pandas `rolling(w).mean().dropna()`), `Statistic.ExponentialMovingAverage` (как pandas
`ewm(alpha, adjust=False)`). На них переведены АКФ остатков ARIMA, ETS, Theta, сезонный признак Theta, Льюнг — Бокс
StateSpace, `TrajectoryAnalysis.Autocorrelation`, скользящее среднее STL, простое сглаживание Theta, AI.DSP
`Filters.MAv` и `Filters.ExpAv` (обёртки над каноном).

| Место | Вход | Было | Стало |
|---|---|---|---|
| `TrajectoryAnalysis.Autocorrelation` | постоянный ряд | нули | NaN во всех лагах (0/0, как statsmodels) |
| АКФ остатков ARIMA, ETS, Theta | почти постоянные остатки (Σ(x − x̄)² ≤ 1e-12) | NaN | значение по формуле; NaN — только при нулевом разбросе |
| `Filters.ExpAv` | `oldPart = 1` | постоянный ряд | `ArgumentOutOfRangeException`: вес нового отсчёта должен лежать в (0; 1] |
| `Filters.ExpAv` | пустой ряд | `IndexOutOfRangeException` | пустой ряд |

### Помощники ядра: угол, градусы, децибелы, проверки, минимум, логистика, softmax, энтропия, НОД, Жаккар

Новые единственные реализации: `AI.Units.Angles`, `AI.Units.Decibels`, `AI.Require`, `AI.HighLevelFunctions.ScalarMinimizer`
(Брент, как scipy `fminbound`), `IntegerMath.Gcd`, `Statistic.Entropy` (как `scipy.stats.entropy`), `StatUtils.Logistic`,
`Softplus`, `Softmax`, `LogSoftmaxValues`, `CircularStatistics.WrapDegrees180`. Копии переведены на них, храповики
`MathOneHomeRatchetTests` держат по одной записи формулы.

| Место | Вход | Было | Стало |
|---|---|---|---|
| `GeoPoint.Normalize`, `AntennaPattern.Wrap180` | 180° | −180° | 180°: канон (−180°; 180°] |
| `SolarPosition` (приведение долготы Солнца) | −1e-20° | 360° | 0° |
| `ClassifierWithLLM` (softmax по top-logprobs) | малая температура | пустой результат (все экспоненты обнулялись) | вероятности: канон с вычитанием максимума, дубликаты токена — log-sum-exp |
| `ClassifierS2V` (softmax) | логиты больше 710 | бесконечность / NaN | вероятности: канон |
| `StatUtils.Softmax` (бывший `LogSoftmax`) | логиты 1000, 1001, 999 | сумма 1 − 5e-14 | сумма 1 до 1e-16: деление на сумму exp(x − max); все логиты −∞ — NaN, как scipy |
| `StatUtils.LogSoftmax` | — | возвращал вероятности под именем логарифмов | `[Obsolete]`, прежнее поведение; логарифмы — `LogSoftmaxValues` |
| `BaseDist.JaccardCoef` | два пустых множества | NaN | 0; параметр `bothEmpty` (Biology `Diversity.Jaccard` передаёт 1 — экологическое соглашение) |
| `Diversity.Shannon` | отрицательная численность | молча пропускалась | `ArgumentOutOfRangeException` (канон `Statistic.Entropy`) |
| `PharmacokineticCalculator`, `KineticsCalculator` | период полувыведения | 0,693 / k | ln 2 / k (на 0,021 % больше) |
| `Huckel` (длина волны перехода) | E = 1 эВ | 1239,84195 нм | 1239,841984 нм: hc из констант AI.Units |
| `TreeLikelihood` (длины ветвей), `DecayChain` (момент наибольшей активности) | — | своё золотое сечение | `ScalarMinimizer` (Брент): совпадение с прежним до 1e-7 |
| `MicrowavePhysics.ToDb/FromDb` | — | — | `[Obsolete]` → `Decibels.FromPowerRatio/ToPowerRatio` |
| `PowderAnalysis.IndexCubic` | точные линии, индицируемые двумя ячейками одинаково хорошо | выигрывала та, чьё отклонение меньше на единицу младшего разряда | меньшая ячейка (большее отклонение должно быть заметно, > 1e-9°); три первые линии ОЦК неотличимы от простой ячейки — нужна седьмая (321) |

### Остаток третьей волны: алгоритмы, нечёткая логика, экономика

| Место | Вход | Было | Стало | Эталон |
|---|---|---|---|---|
| `MAPFSolution` и все 13 решателей MAPF | 38 разрешимых задач 6×6, 2–5 агентов | недопустимые решения без признака отказа: ICTS 15, PushAndSwap 17, PushAndRotate 24, PBS 12, LaCAM 3 | `IsSolved` и `FailureReason` (`FindViolation`) ставятся проверкой перед возвратом; недопустимое решение помечено, а не молчит | CBS (38 из 38) |
| `ICTS` | там же | жадный однопроходный подбор путей по MDD | совместный поиск по MDD без столкновений и встречных обменов: решены все 38, сумма времён равна CBS | CBS |
| `PushAndRotate` | там же | вращение ставило агентов на место предыдущего, последний — в клетку рядом с первым (прыжки) | цепочка сдвигается вперёд одним ходом (поезд до свободной клетки или вращение не короче трёх) | `IsValid` |
| `PushAndSwap` | там же | обмен делал третий ход через клетку | обмен не выполняется; где без него нельзя — `IsSolved = false` | `IsValid` |
| `LaCAM`, `LaCAMStar` | там же | встречный обмен не проверялся (3 из 38) | ход, дающий обмен, отбрасывается (`SpaceTimePlanner.StepCollides`) | `IsValid` |
| `TarjanSCC`, `KosarajuSCC`, `ArticulationBridges`, `Dinic`, `KuhnMatching` | цепочка из 20 000 вершин | переполнение стека, процесс падает | ответ: обход с явным стеком | Косарайю ↔ Тарьян, перебор, Эдмондс — Карп, Хопкрофт — Карп |
| `DPOP` | агенты (0,0), (10,0); задачи (1,0), (9,0) | 0 назначений | 2, стоимость 2; точный UTIL по множеству занятых задач, совпадает с оптимумом; больше 2²² контекстов — `ArgumentException` | `OptimalAllocation` |
| `MaxSum` | тот же вход, Value = 1 и 100 | 0 назначений | 2, стоимость 2; сообщения как у паросочетания наибольшего веса, `Value` — только в `TotalValue` | `OptimalAllocation` |
| `ADOPT` | случайная 6×6 | 0 из 6 | полное назначение: запоминается лучший отремонтированный цикл | `OptimalAllocation` |
| `DSA`, `MGM` | агенты (10,0), (0,0); задачи (1,0), (9,0) | стоимость 18 (ходов нет) | 2: ход — свободная задача или обмен с держателем; на 20×20 — не хуже 1,031 оптимума (было 229 против 21) | `OptimalAllocation` |
| Решатели TaskAllocation | агент с `Capacity = 2` | DPOP, MaxSum, ADOPT, DSA, MGM давали агенту одну задачу | места по вместимости, как у остальных решателей | `OptimalAllocation` |
| `FuzzyClassifier.ClassifyProbVector` | 6 точек двух классов, вход (0,25; −3) | 4,072 и −3,072 | степени принадлежности, делённые на сумму: [0; 1], сумма 1; все степени нулевые — `InvalidOperationException` | определение |
| `FLV` операторы `&` и `\|` | 0,3 и 0,8 | 0,24 и 0,86 (произведение, вероятностная сумма) | 0,3 и 0,8 (Заде); прежнее — `FLV.And/Or(…, FuzzyNorm.Product)` | решение владельца Д21 |
| `FuzzySetGenerator.And/Or` без параметра | — | Ягер, w = 1 | Заде; Ягер — `FuzzyNorm.Yager`, старая перегрузка с `double w` — `[Obsolete]` с прежним поведением | Д21 |
| `RiskParity`, иерархический паритет | 6 активов, два фактора | порядок «ближайший к последнему» (0, 1, 4, 2, 3, 5), вес шестого 0,7438 | дерево одиночной связи остовом Крускала (5, 0, 1, 4, 2, 3), вес 0,6561 | scipy `linkage(single)` + PyPortfolioOpt HRPOpt, 1e-12 |
| `MarketingMixModel.Fit` | канал без эффекта; канал с почти постоянными затратами | предупреждений нет | предупреждение по каналу: \|t\| < 2 (ошибка вклада больше 50 %) или вклад больше всех продаж; причина — коэффициент вариации затрат; `ChannelEffect.ContributionRelativeError` | решение владельца В3 |
| `Arima.AutoFit` | стационарный MA(2), θ = (1; 0,5) | d = 1, ARIMA(2,1,2) | d = 0: KPSS ядра на 5 %, как `pmdarima ndiffs(test="kpss")` | pmdarima |

`SequentialTest`: требование не меньше 30 наблюдений (запись от 2026-11-30) подтверждено владельцем и остаётся.

## 2026-11-30

### Срочные ошибки: геометрия и Earth

| Место | Вход | Было | Стало |
|---|---|---|---|
| `CircleFit.AlgebraicFit` (`geom.fit_circle`) | окружность r = 5 со сдвигом 1e6 | r = 40,29 | 5: центрирование и канон МНК (QR) вместо нормальных уравнений в исходных координатах; точки на прямой — `ArgumentException` |
| `Homography.EstimateDLT` | 8 пар точек | побитово равно оценке по первым четырём парам | DLT по всем парам с нормировкой Хартли, решение — сингулярный вектор канона `SingularValueDecomposition`; разная длина наборов и вырожденная конфигурация — `ArgumentException` |
| `AstronomicalTime.ToDateTime` | каждая секунда суток | 704 момента из 86 400 на 60 с раньше (00:01:00 → 00:00:00) | 0: счёт по тикам, округление до миллисекунды |
| `AstronomicalTime.JulianDate`, `ToDateTime` до 1582 года | 1500-03-01 12:00 | туда-обратно 1500-02-20 (юлианский календарь в одну сторону) | 1500-03-01: пролептический григорианский, как `DateTime` |
| `JulianDate` с `DateTimeKind.Unspecified` | 2024-06-21 12:00, машина UTC+3 | 2 460 482,875 (как местное время) | 2 460 483,0: `Unspecified` — это UTC (одно закрытое правило `AstronomicalTime.AsUtc`) |
| `SolarPosition.HourAngle` | тот же момент как `Local` | высота 44,12°, азимут 243,90° | 57,68°, 179,39°; угол приведён к [−180°; 180°) |
| `GeoBounds.Around` / `GeoIndex.WithinRadius` | круг у полюса; край по широте; касательный меридиан | 0 точек | 1: угловой радиус по той же сфере, что и расстояние, asin(sin δ / cos φ), рамка на все долготы у полюса |
| `GeoIndex.Within` | — | перебирал все точки | обходит только накрытые ячейки (или занятые, если их меньше) |

### Срочные ошибки: финансы и продукт

| Место | Вход | Было | Стало | Эталон |
|---|---|---|---|---|
| `MeanVariance.Optimize` — граница, минимум дисперсии (и копия в `CvarOptimization`) | μ = [0,08; 0,12; 0,04; 0,15] | проекционный градиент: все 25 точек границы мимо, 13 — равные веса; минимум дисперсии 0,091982 | канон `QpSolver`: все точки на границе; минимум дисперсии 0,091862, вес второго актива 0 | scipy SLSQP |
| то же, диапазон целей | — | от min μ до max μ без учёта границ весов | доходности, достижимые при границах; несовместные границы — `ArgumentException` | — |
| `ScoreMetrics.Evaluate` — KS и ROC | все баллы равны | KS = 1, ROC лесенкой | KS = 0, ROC — диагональ (равные баллы переходят порог вместе) | `ks_2samp` |
| `VarBacktesting` — Кристофферсен (независимость) | 5 пробоев из 250, подряд нет | 0 | 0,20493 (0·log 0 = 0) | формула |
| `VarBacktesting` — светофор | 5 пробоев из 250 при 99 % | зелёная (правило E + 2√E) | жёлтая: биномиальный закон, P(X ≤ k) < 95 % — зелёная, < 99,99 % — жёлтая | базельская таблица 0–4 / 5–9 / 10+ |
| `SequentialTest.Run` | A/A, 2000 прогонов, α = 5 % | 13,8 % (средние) и 22 % (конверсии) ложных остановок | 1,55 % и 0,85 %: прогрев 30 наблюдений (меньше — `ArgumentException`), несмещённая потоковая дисперсия (`RunningMoments`), для конверсий — по объединённой доле | — |
| `ParetoNbdModel.ExpectedTransactions` (и CLV) | параметры CDNOW, s = 0,606 | 0 | 1,455123; при s = 1 — предел с логарифмом; NaN больше не превращается в 0 | mpmath |
| `Arima` — MA(q ≥ 2) | MA(2), θ = (1,0; 0,5), n = 800 | (0,7495; 0,2505) — упор в границу | (0,9889; 0,5194): коэффициенты MA — стационарная AR со сменой знака (область обратимости) | statsmodels (0,9896; 0,5193) |

### Срочные ошибки: графы, логика, нечёткие множества, моделирование, биология

| Место | Вход | Было | Стало |
|---|---|---|---|
| Алгоритмы путей `GraphW` (Дейкстра, Беллман — Форд, Флойд, Джонсон, A*, двунаправленная Дейкстра, Fringe, IDA*, Йен) | `AddEdge(1, 0, 5)`, путь 0 → 1 | недостижимо | 5: неориентированное ребро читается в обе стороны (`e.Other(v)`), предок при восстановлении пути — другой конец ребра |
| то же | 32 случайных неориентированных графа | у Дейкстры, Беллмана — Форда, Флойда, Джонсона неверна половина расстояний | все совпадают с эталоном |
| `graph.of(…, directed: false)` (скрипт) | — | ребро укладывалось двумя дугами, Крускал видел его дважды | одно ребро `AddEdge` |
| `InferenceEngine.Infer` (`o.infer()`) | `Dog subClassOf Animal`, `tom type Dog`, `rex type Animal` | `rex type Dog`, `tom subClassOf Animal`, … | `tom type Animal` — правила RDFS (rdfs9, rdfs7, транзитивность rdfs11/rdfs5), только новые триплеты без повторов |
| `BayesianInference.UpdateProbabilities` (`logic.bayes`) | правдоподобие не для всех гипотез | сумма апостериорных 1,4 | `ArgumentException` (в скрипте — ошибка с именами гипотез); апостериорные — канон `Bayesian.CalcAposteori`; невозможное наблюдение — ошибка вместо равномерного распределения |
| `FuzzyMembershipShapes.Triangular/Trapezoidal` (`fuzzy.triangle/trapezoid`) | плечо: a = b или b = c (c = d) | принадлежность в вершине 0 | 1 |
| `SimulationEngine.RunToCompletion(limit)` | 5 событий, предел 2, затем продолжение | выполнены 1, 2, 4, 5 | все пять: предел проверяется до извлечения события |
| `SequenceEvolution` (вставки и выпадения) | λ = 800 / 1000 / 5000 | в среднем 744 события | λ: канон `RandomEngine.NextPoisson` |
| `Mendel.TestRatio` (`bio.mendel`) | 5 особей в классе с нулевой ожидаемой долей | χ² 0,556, p 0,757, «согласуется» | `ArgumentException`: расщепление не согласуется; χ² — канон `StatInference.PearsonChiSquareGoodnessOfFit` |

### Правило NaN: минимум, максимум, сумма, пустая выборка

Продолжение правила «NaN как в numpy, пропуск — явно» (параметр `skipNaN` или область `NaNPolicy.Skip()`).
Новый канон: `Statistic.Minimum / Maximum / Sum(span, skipNaN)`.

| Вызов | Было | Стало |
|---|---|---|
| `Vector.Min/Max`, `Statistic.MinimalValue/MaximalValue`, `Matrix.Min/Max` на `[1, NaN, 2, 4]` | 1 / 4 (NaN выброшен; `Matrix.Min/Max` уже давали NaN) | NaN; `Min(skipNaN: true)` или область — 1 / 4 |
| `Matrix.Sum()` на данных с NaN | сумма без NaN | NaN; `Sum(skipNaN: true)` — прежнее |
| `stat.min / stat.max / stat.sum` (скрипт) | число без NaN (`stat.sum` — уже NaN) | NaN; `skip_nan: true` — число |
| Минимум и максимум пустой выборки | `double.MaxValue` / `double.MinValue` (`Vector`), 0 (`MinimalValue`), исключение LINQ (`Matrix`) | `InvalidOperationException` «Минимум пустой выборки не определён» |
| Все значения NaN при пропуске | 0 или ±MaxValue | NaN |
| Среднее пустой выборки (`MeanAndVariance`, `Vector.Mean`, `ExpectedValue`, `ExpectedValueAbs`) | 0 | NaN |
| Выборочная дисперсия и ковариация одной точки (делитель n − 1) | 0 | NaN (генеральная — 0); пустая выборка — NaN |
| Сумма пустой выборки | 0 | 0 |
| `Statistic.HistogramCounts` | NaN выбрасывался без счёта | перегрузка с `out int skippedNaN` — сколько NaN не вошло |

Пропуск задан явно там, где он нужен по смыслу: границы осей графиков AI.Charts (NaN — разрыв линии), обучение
`prep.minmax` (как `prep.zscore` и MinMaxScaler sklearn), границы гистограммы экземпляра `Statistic`. У z-оценок одно
значение — по-прежнему постоянная выборка (z = 0).

### Встроенные подсчёты на канон

**`Tally.StandardDeviation` (AI.Simulation).** Накопитель считал наивной формулой (Σx² − (Σx)²/n)/(n − 1) и терял все
знаки на значениях с большим общим уровнем. Теперь — потоковый канон `AI.Statistics.RunningMoments` (Уэлфорд над
значениями, сдвинутыми на первое наблюдение). Десять значений offset + 0,1·k, эталон — точный счёт в рациональных числах:

| offset | Было | Стало | Эталон |
|---|---|---|---|
| 1e6 | 0,30298 | 0,3027650354 | 0,30276503541829375 |
| 1e8 | 0 | 0,3027650365 | 0,30276503650345843 |
| 1e9 | 15,0849 | 0,3027650267 | 0,30276502666007726 |
| 1e10 | 120,680 | 0,3027648954 | 0,3027648954154687 |

Правила краёв `Tally` прежние: без наблюдений среднее 0, меньше двух наблюдений — СКО 0.

**Около 30 встроенных формул дисперсии и ковариации** (финансы: DCF, Лонгстафф — Шварц, roll rate, метрики портфеля,
ребалансировка, EVT, ликвидность, VaR Монте-Карло; θ и корреляция CUPED; CausalForest; PSM; бутстрап квантильной
регрессии; Theta-тренд; IRT EAP; химия; `MetricsForRegression.RSquared`; Тьюки; EM; `LineFit.Tls`) считаются каноном
`Statistic.CalcVariance / CalcStd / Cov / Pearson / SumOfSquaredDeviations`. Формулы и делители прежние (у каждого
места свой: n − 1 для выборочных оценок, n в отборе дескрипторов QSAR, без деления — полные суммы для R²);
результаты меняются только в последних знаках (два прохода с поправкой вместо одного прохода по среднему).

## 2026-11-29

### МНК: одно разложение на все уравнения; MMM и IV

**Одно разложение на систему уравнений.** `OrdinaryLeastSquares.FitMany(design, responses)` — несколько откликов на одну
матрицу плана: QR и SVD множителя R один раз, отражения применяются ко всем откликам. Результат по каждому отклику
побитово тот же, что у `Fit` (тест `FitMany_IsBitIdentical_ToSeparateFits`; стенд эконометрики «до/после» — ни одного
изменившегося числа). На него переведены уравнения VAR, полные и ограниченные регрессии теста Гренджера (было
k + k(k − 1) разложений, стало 1 + k), уравнения VECM и вспомогательные регрессии Йохансена (2k → 1).
`LeastSquaresFit.Table` строится при первом обращении: системам нужны только оценки и остатки, а квантили и p-значения
Стьюдента были самой дорогой частью. Числа не меняются.

Время (медиана, мс; машина свободна; три прогона подряд):

| Вызов | 17002f4 (до этапа 2, нормальные уравнения) | cd5ae0d (этап 2, QR) | сейчас |
|---|---|---|---|
| OLS, n = 2000, k = 10 | 0,42 | 0,53 | 0,58 |
| OLS + HC1 | 0,88 | 0,74 | 0,76 |
| VAR(4), T = 500, k = 4 | 2,69 | 7,04 | 2,87 |
| `SelectOrder(8)` | 29,7 | 165,6 | 43,5 (разброс 36–62) |

**MarketingMixModel: гребень.** Штраф — на коэффициенты в стандартизованных единицах (`LeastSquaresOptions.StandardizedRidge`:
λ·Σ(s_j·b_j)²), поэтому сила не зависит от масштаба регрессоров. Умолчание `MmmInput.Ridge` — `NaN`: сила выбирается
обобщённой перекрёстной проверкой в закрытой форме (`OrdinaryLeastSquares.SelectRidge`, GCV = n·RSS/(n − tr H)², сетка
λ = n·10^e, e = −6…2), преобразования подбираются по той же GCV. Выбранная сила — `MmmResult.Ridge`; на краю сетки —
предупреждение в `MmmResult.Warnings`. Отрицательная сила — отказ.

| Данные: 104 недели, ТВ и интернет, истинная доля медиа 0,263, истинный вклад ТВ 22,78 млн | Было (`Ridge = 1` в исходных единицах) | Стало (по умолчанию, GCV: λ = 0,104) |
|---|---|---|
| Доля медиа | 0,130 | 0,174 |
| Вклад ТВ, ROI ТВ | 15,07 млн, 4,07 | 22,05 млн, 5,95 |
| Вклад интернета, ROI | 3,26 млн, 1,27 | 2,55 млн, 1,00 (затраты почти постоянны — вклад не идентифицируется ни одной настройкой) |
| R² | 0,978 | 0,992 |
| При явном `Ridge = 1` | 0,130 | 0,174 (тот же штраф в стандартизованных единицах почти не сжимает) |

**DemandElasticity.EstimateIv.** R² структурный (как Stata/statsmodels) — без изменений. F первой ступени уже был в
`ElasticityResult.FirstStageF` и в толковании (метрика и предупреждение о слабом инструменте при F < 10); сверено со
стендом разведки: 136,397 против эталона 136,397.

### Честность результатов: NaN, LimitedDependent, sMAPE

**NaN в описательной статистике (Я1).** По умолчанию, как в numpy, `NaN` попадает в результат. Пропуск — явно:
параметр `skipNaN` (`StatUtils.MeanAndVariance`, `Statistic.ExpectedValue(…, skipNaN)`) или область
`using (NaNPolicy.Skip()) { … }` — ограничена блоком и потоком выполнения (`AsyncLocal`), глобального флага нет.

| Вызов, вход `[1, NaN, 2, 4]` | Было | Стало |
|---|---|---|
| `Vector.Mean()`, `Statistic.ExpectedValue`, `Matrix.Mean()` | 2,3333 (NaN молча выброшен) | NaN; в области `NaNPolicy.Skip()` — 2,3333 |
| `Vector.Std()`, `Dispersion()`, `Statistic.CalcVariance/CalcStd` | 1,5275 / 2,3333 | NaN |
| `StatUtils.MeanAndVariance(data)` без `skipNaN` | среднее и дисперсия по 3 значениям, count = 3 | NaN, NaN, count = 4 |
| `Statistic.Cov`, `Statistic.Pearson`, `CorrelationCoefficient` | по парам без NaN | NaN |
| `Statistic.Skewness`, `ExcessKurtosis` | по значениям без NaN | NaN |
| `Statistic.ZScores` | NaN на своём месте, остальные — по значениям без NaN | все NaN |
| `Statistic.ExpectedValueAbs` | по значениям без NaN | NaN |
| `stat.mean`, `stat.std`, `stat.var` (AI-скрипт) | число | NaN; `skip_nan: true` — число |

Где пропуск нужен по смыслу, он задан явно: `Vector.NanToMean`, `Matrix.NanToMean` (заполнение пропусков средним по
известным значениям), `prep.zscore` и `prep.augment` (параметры нормировщика по известным значениям, как StandardScaler
sklearn). `table.describe` и `ZNormalizer` и прежде отбирали значения сами. `Statistic` (конструктор сводки) и
`MinMaxScale` — по общему правилу. `MaximalValue/MinimalValue`, `Vector.Min/Max`, `Matrix.Sum` пока выбрасывают NaN, как
прежде.

Сигнатуры: у `StatUtils.MeanAndVariance` параметр `skipNaN` стал `bool?` со значением по умолчанию `null` (правило
`NaNPolicy`); у `StatModule.Mean/Std/Variance` — необязательный `skipNaN`. Исходный код вызывающих компилируется без
правок, собранные против старой версии сборки — нет (двоичная несовместимость).

**LimitedDependent (Я2).** У пробита, Пуассона, отрицательной биномиальной и тобита — канал `Warnings`, как у логита
ядра и VAR: «информационная матрица необратима: ошибки, z и p не определены (NaN)», «метод Ньютона не сошёлся».
У тобита `Converged` — признак сходимости поиска Нелдера — Мида (прежде всегда `true`), при неположительно
определённом гессиане — предупреждение.

**sMAPE (Я3).** `ForecastMetrics.SMape(actual, forecast, out int skipped)` сообщает, сколько точек не вошло в среднее
(факт и прогноз оба нулевые, 0/0); значение прежнее. `BacktestSummary.SMapeSkipped` и предупреждение в толковании
бэктеста, если таких точек больше нуля.

### Эконометрика: исправления тестов и моделей

Эталоны — `Tools/EconGolden/export_econ_fixes_golden.py` → `Golden/econometrics_fixes.json` (statsmodels, scipy), тесты
`EconometricsFixesGoldenTests`. Числа «было» — стенд разведки эконометрики и продукта на тех же данных.

| Вызов | Было | Стало | Эталон |
|---|---|---|---|
| `VectorAutoregression.SelectOrder` (и `ts.var` без порядка), VAR(1), T = 60, 200 рядов: доля порядка 1 по AIC | 3 % (порядок 6 — 61,5 %) | 80,5 % | statsmodels `select_order`: 80,5 % — критерии всех порядков на одной выборке, выбранный порядок оценивается на всей |
| `DynamicPanel.ArellanoBond`: статистика Саргана, среднее S/df при верных инструментах | 0,489, отвержений 0 % | 0,979 | χ²(df): 1. σ² уровней = Δêᵀ·Δê/(2n), как `xtabond` |
| `DynamicPanel.ArellanoBond` при точной идентификации: Сарган | 0 и p = 1 | NaN и NaN | тест не определён |
| `PanelData.Fit(FixedEffects, clusterByUnit: false)`: ошибка β₁ (HC1) | 0,09133 | 0,10016 | LSDV statsmodels HC1 0,10016 — степени свободы n − k − N |
| `PanelData.Fit(FixedEffects)`: `ResidualScale`, `SigmaError` | 0,8922 / 0,9719 | 0,9784 / 0,9784 | √(RSS/(n − k − N)) LSDV |
| `PanelData.Fit(RandomEffects)`: θ, σ_u (σ_e от фиксированных эффектов) | 0,26510 / 0,36615 | 0,26015 / 0,36323 | Свами — Арора с σ_e² LSDV |
| `PanelData.Fit(RandomEffects)`: β₁, β₂ | 1,65168 / −0,56657 | 1,65398 / −0,56674 | statsmodels на преобразованных данных: 1,65398 / −0,56674 |
| `PanelData.Hausman` | 12,498 (после этапа 2; до него 11,69) | 24,148 | общая σ эффективной оценки (sigmamore): σ²_RE·[(X̃ᵀX̃)⁻¹ − (XᵀX)⁻¹_RE], не зависит от вида ошибок оценок |
| `PanelData.Fit(TwoWayFixedEffects, clusterByUnit: false)`, сбалансированная панель: ошибка эластичности | 1,4228 | 0,1056 | к отклику больше не прибавляется общее среднее (оно попадало в остатки) |
| `PanelData.Fit(TwoWayFixedEffects)`, несбалансированная панель: эластичность | −1,1025 | −1,5013 | LSDV −1,5013: попеременное вычитание средних до сходимости |
| `PanelData.Fit(TwoWayFixedEffects)`: R² | нецентрированный, с прибавленным средним | внутригрупповой (0,8335 на сбалансированной панели) | — |
| `PanelData.Fit(TwoWayFixedEffects)`: остаточные степени свободы | n − k | n − k − (N + T − число связных частей) | LSDV |
| `DemandElasticity.Estimate(PanelFixedEffects)`: несбалансированная панель | −1,1025, ошибка 0,2183 | −1,5013, ошибка 0,1578 | LSDV statsmodels: −1,5013 / 0,1578 |
| `DemandElasticity.Estimate(PanelFixedEffects)`: сбалансированная панель, ошибка | 0,0979 | 0,1151 | LSDV 0,1151 (df = 34) |
| `DemandElasticity.Estimate(PanelFixedEffects)`: `Observations` | n − товары − периоды (34) | n (48) | число наблюдений, как в описании свойства |
| `Garch.Fit(Egarch).Forecast[0]` | 0,7977 | 0,7421 | ln h = ω + α(\|z\| − √(2/π)) + γz + β·ln h_T с последним шоком |
| `LimitedDependent.Fit(Tobit)`: `NullLogLikelihood` | −449,89 (ℓ − R²·n/2) | −477,71 | максимум правдоподобия тобита со свободным членом |
| `LimitedDependent.Fit(Tobit)`: `McFaddenRSquared` | 0,1266 | 0,1774 | из нулевого правдоподобия |
| `LimitedDependent.Fit(Tobit)`: `Fitted` (среднее; первое наблюдение) | 0,757; 1,2812 | 1,0973; 1,5435 | E[y\|x] = Φ(xb/σ)·xb + σ·φ(xb/σ); при точке цензурирования c — с c·Φ((c − xb)/σ) |
| `LimitedDependent.Fit(Tobit)`: средние предельные эффекты при c ≠ 0 | Φ(xb/σ)·β | Φ((xb − c)/σ)·β | — |
| `LimitedDependent.Fit(NegativeBinomial)`: `NullLogLikelihood` | −621,44 (α полной модели) | −614,36 | statsmodels llnull: свободный член и своя α |
| `EconMath.Hyp2F1(1, 2, 2.5, 0.999999)` (BG/NBD, Pareto/NBD) | 370,52 (ряд оборван на 20 000 членах) | 2 353,198 | scipy `hyp2f1`: z < 0 — Пфафф, z > 0,9 и нецелое c − a − b — переход к 1 − z; несошедшийся ряд — NaN |
| `EconMath.Hyp2F1(2, 3, 4, 0.999)` | 2 967,44389455 | 2 967,44390066 | scipy |
| `StatInference.TTestTwoSample`: степени свободы Уэлча | округлялись до целого | дробные | `scipy.stats.ttest_ind(equal_var=False)` |
| `Cuped.Apply`: p после коррекции (стенд продукта) | 0,0958 (нормальный закон) | 0,1130 | Уэлч scipy |
| `Cuped.Apply`: p без коррекции | 0,90016 | 0,90147 | Уэлч scipy |
| `Cuped` интервал в толковании | ±1,96·SE | квантиль Стьюдента со степенями свободы Уэлча (`AdjustedConfidenceLow/High`) | — |
| `DifferenceInDifferences.Estimate`: двусторонние эффекты на выборке, где воздействие не идентифицировано (все обработаны в один период) | 0 | NaN | — |
| `DifferenceInDifferences.Estimate`: вырожденные бутстрап-выборки | молча отбрасывались | отбрасываются, число — в `DidResult.Warnings` | — |

**Одно решение линейного ОММ.** 2МНК, второй шаг ОММ и разностный ОММ Ареллано — Бонда решаются одним внутренним
`LinearGmm.Solve` (было три копии; четвёртая, в `Numerics/Ols.cs`, удалена на этапе 2). Числа не изменились.

**Канон МНК.** `LeastSquaresOptions.AbsorbedParameters` — поглощённые преобразованием параметры (фиксированные эффекты):
σ² = RSS/(n − r − m), поправки HC1 и Ньюи — Уэста — на n − r − m, кластерная — на n − r (как `xtreg, fe vce(cluster)`),
AIC/BIC считают r + m параметров. `LeastSquaresFit.NormalizedCovariance` — (XᵀWX)⁺ без σ² (как `normalized_cov_params`).
По умолчанию m = 0, прежние результаты не меняются.

**Новое без изменения старого:** `PanelData.Fit(dataset, estimator, RobustVariance)`, `PanelResult.ResidualDegreesOfFreedom`
и `Warnings`, `DidResult.Warnings`, `CupedResult.AdjustedConfidenceLow/High`, `InterpretationBuilder.Warnings`.

### Одна регрессия и общие тесты в ядре

**МНК.** Единственная реализация — `AI.Statistics.OrdinaryLeastSquares` (ядро): обычный, взвешенный, с гребнем;
ковариации классическая, HC0–HC3, Ньюи — Уэст, кластерная. Канон выбран сверкой всех прежних копий со statsmodels
(`OlsFit`, `Numerics.Ols`, `LinearRegression.FitDesign`, `MultipleRegression`, `CtrlModule.LeastSquares`, `LineFit`,
`LinearFit`, парная `LinearRegression` AI.ML): все решали нормальные уравнения и ни одна не прошла плохо обусловленные
данные и сдвиг 10⁸, поэтому канон новый — QR (Хаусхолдер) и SVD множителя R, при столбце констант регрессоры
центрируются. `SingularValueDecomposition` переехало в ядро (`AI.ClassicMath.MatrixUtils.Svd` — `[Obsolete]`-переходник).

| Данные | Прежние копии | Канон | Эталон |
|---|---|---|---|
| многочлен степени 12 на [0; 1] (обусловленность 7·10⁸): расчётные значения | ошибка до 2.7·10⁻⁴…1.2·10⁻² от разброса y; `MultipleRegression` — исключение | совпадают со statsmodels до 10⁻⁹ | statsmodels OLS |
| сдвиг 10⁸, два регрессора | исключение «матрица вырождена» во всех многомерных копиях | наклоны 0.49995, −1.19235 | та же модель в центрированных регрессорах (statsmodels на исходных данных отбрасывает сингулярное число и даёт 0.578 и −0.578) |
| две одинаковые колонки | исключение или гребень 1e-9 | решение наименьшей нормы (1.011 и 1.011, как pinv statsmodels) и предупреждение «регрессоры линейно зависимы: ранг 2 из 3» | statsmodels |
| p-значение МНК | `OlsFit.PValue` — по нормальному закону | по t(n − r) | statsmodels |
| взвешенный R² (math № 29) | от невзвешенного среднего: 0.574788 | от взвешенного среднего: 0.574772 | statsmodels WLS |

**Логит.** Единственная реализация — `AI.Statistics.BinaryLogit` (метод Ньютона, Холецкий информационной матрицы);
p-значения и интервалы — по нормальному закону, как `statsmodels.Logit`. При необратимом гессиане коэффициенты
остаются, ошибки — NaN, предупреждение в результате.

**Одно правило p и интервалов** — `CoefficientEstimate.Table`: t(n − r) для МНК, нормальное для моделей правдоподобия.

**Общие тесты в `StatInference`:** `BreuschPaganTest` (версия Кенкера, n·R², как statsmodels), `NestedFTest` (F по RSS),
`HausmanTest` (полная матрица, псевдообратная, df = ранг), `InformationCriteria`, `JohansenCriticalValue` (таблица
statsmodels для константы вне соотношения).

**Переведены на канон** все регрессии: эконометрика (`LinearRegression`, логит `LimitedDependent`, вспомогательные
регрессии тестов), экономика (эластичности, MMM, ARIMA с регрессорами, кросс-эластичности, винтажи; логиты Uplift,
Scorecard, банкротства, калибровки), `ml.linreg/multireg/polyreg`, `ctrl.identify`, `geom.fit_line`, химическая
калибровка `LinearFit`, QSAR, психологические законы. `Numerics.Ols` и `Numerics.LogisticRegression` удалены
(внутренние). Таблица коэффициентов в эконометрике одна (было 6 мест, 3 правила); литерал 1.96 убран из таблиц.

| Вызов | Было | Стало | Эталон |
|---|---|---|---|
| `Diagnostics` Бройш — Паган (данные стенда) | 0.7551, p 0.860 (полусумма двух форм) | 1.5103, p 0.680 (Кенкер) | statsmodels `het_breuschpagan` |
| Йохансен, 95 %, след для r = 0/1/2 из трёх рядов | 34.91 / 19.96 / 9.24 (таблица другой постановки) | 29.80 / 15.49 / 3.84 | statsmodels `coint_johansen(det_order=0)` |
| Йохансен на ряду joh2 | ранг 0 | ранг 1 | statsmodels |
| ADF, 5 % при n / c / ct | −1.95 / −2.86 / −3.41 (асимптотика) | −1.942 / −2.876 / −3.433 при T = 200; поправка на объём выборки по МакКиннону (2010) | statsmodels `adfuller` |
| ADF: p-значение | нет | `UnitRootTest.PValue` (МакКиннон 1994) | statsmodels `mackinnonp` |
| F регрессии при HC1 | 48.71 (классическая формула) | 21.94 (тест Вальда) | statsmodels |
| критическое t при df = 201 | 1.95996 (скачок к нормальному при df > 200) | 1.97184 | `scipy.stats.t.ppf` |
| Хаусман для инструментов | 45.36 / 34.51 (диагональная форма, коэффициенты выбрасывались) | 61.23 при df = 1 | регрессионный тест Дарбина — Ву — Хаусмана |
| p логита, пробита, Пуассона, тобита, 2МНК, ОММ, квантильной регрессии | по t(n − k) | по нормальному закону | statsmodels |
| Ньюи — Уэст | без поправки | с поправкой n/(n − k) (`use_correction=True`) | statsmodels |
| R² регрессии без свободного члена | центрированный | нецентрированный | statsmodels |
| AIC отрицательной биномиальной | без параметра α | с α (+2) | statsmodels |
| `LineFit.Ols` / `geom.fit_line` при x + 10⁸ (Г2) | наклон −1.019 | 1.6598 | центрированная модель |
| `ctrl.identify` при нулевом входе | гребень 1e-9 давал a = −0.6999999996 | a = −0.7, b = 0 и предупреждение | точное решение МНК |
| `ml.linreg` при постоянном x | дисперсия x молча заменялась на 1e-9 | наклон 0 и предупреждение о линейной зависимости | — |
| `DemandElasticity` p-значения | по нормальному закону (2.1e-129) | по t(n − k) (3.2e-80) | statsmodels |
| `DemandElasticity.EstimateIv` R² | R² второй ступени по прогнозу цены (0.723) | структурный 1 − RSS/TSS по фактическим остаткам (−0.366), как Stata | — |
| `MarketingMixModel`: гребень | не штрафовал первый медиаканал, штрафовал свободный член | штрафует всё, кроме свободного члена; при `Ridge = 1` доля медиа 0.469 → 0.099 | — |
| точная подгонка (наблюдений столько же, сколько параметров) | работала в парных копиях | оценки есть, ошибки NaN и предупреждение (как statsmodels) | statsmodels |

### Плотная линейная алгебра: одно LU, Холецкий вместо обращения, эконометрика на Matrix, SVD и PCA

**LU.** Разложение общего вида одно — `AI.HighLevelFunctions.LuDecomposition` (ядро), схема та же, что у
`scipy.linalg.lu_factor`. Через него считают `Matrix.Determinant`, `Matrix.GetInvertMatrix`,
`Matrix.ToTriangularMatr`, `mat.det`, `mat.inv`, `mat.solve`, `mat.lu`. `AI.ClassicMath.MatrixUtils.LU`,
`AI.MathUtils.Algebra.Gauss` и `Kramer` помечены `[Obsolete]` и считают канон. Вырожденность — относительный
порог `n·ε·‖A‖∞`; решение и обращение вырожденной матрицы — `InvalidOperationException` с номером столбца,
который линейно зависит от предыдущих.

| Вызов | Было | Стало |
|---|---|---|
| `mat.det` и `LU.Determinant` вырожденной матрицы `[[1,2,3],[4,5,6],[7,8,9]]` | исключение «LU-разложение невозможно» (абсолютный порог 1e-15) | 6.7e-16 — произведение ведущих элементов, как `numpy.linalg.det` |
| `mat.det` матрицы с нулевым столбцом | исключение | 0 |
| `mat.solve`, `mat.inv`, `GetInvertMatrix` вырожденной матрицы | «Матрица вырождена…» без указания места | «Матрица вырождена: столбец 3 из 3 линейно зависит от предыдущих…» |
| `GetInvertMatrix` нулевой матрицы | «Matrix is zero» | «Матрица вырождена: столбец 1 из n…» |
| `Gauss.SolvingEquations(A, b)` | портил входные `A` и `b`; абсолютный порог 1e-12 | входы не меняются; относительный порог |
| `Kramer.SolvingEquations` | n + 1 определитель, отказ при `|det| < 1e-12` (отвергал хорошо обусловленные матрицы малого масштаба) | одно LU-разложение, относительный порог |
| `Homography.EstimateDLT` на вырожденной конфигурации точек | столбцы с ведущим элементом < 1e-15 молча пропускались | исключение |
| `Affine3D.Inverse` вырожденной матрицы | «Матрица вырождена.» | сообщение с номером столбца |

**SVD.** `Svd.Decompose` отдаёт сингулярные числа по убыванию (как `numpy.linalg.svd`) и переставляет столбцы
U и V вместе с ними. Столбцы U при нулевых сингулярных числах дополнены до ортонормированного набора (раньше —
нулевые столбцы). `mat.svd` возвращает числа в том же порядке.

| Вызов | Было | Стало |
|---|---|---|
| `mat.svd(diag(1, 5, 3)).sigma` | [1, 5, 3] | [5, 3, 1] |
| `StructureAlignment.Align` (Кабш), зеркальная пара из 25 атомов | RMSD 18.148: поправка на отражение ложилась не на наименьшее сингулярное число | 13.180 = numpy |
| то же, правая спираль против левой (12 Cα) | 10.364 | 3.105 = numpy |
| `StructureAlignment.Align` плоской молекулы: `Rotation` | вырожденная (не ортогональная) матрица | поворот, RᵀR = I, det = 1 |

**PCA.** `AI.ML…PCA` — сингулярное разложение центрированных данных, как `sklearn.decomposition.PCA`
(ковариационная матрица не строится). `Transform` вычитает средние обучения; знак компоненты — как в sklearn
(наибольший по модулю элемент положителен); новое свойство `Mean`. `FactorModels.PrincipalComponents` (экономика)
считает этим же PCA.

| Вызов | Было | Стало |
|---|---|---|
| `PCA.Transform` (и `p.transform` в скрипте) | проекция нецентрированных данных: первая координата облака из 60 точек −0.2376 | 1.4333 = sklearn `transform` |
| `PCA.Eigenvalues` | собственные числа ковариационной матрицы (Якоби) | σ²/(n − 1) по SVD; совпадают до 1e-12 |
| `FactorModels.PrincipalComponents`: знак нагрузок и факторов | как выпало у метода Якоби | по правилу sklearn |

**Эконометрика на Matrix.** Подложка на `double[,]` удалена: `EconMath.Inverse`, `EconMath.SolveLinear`,
`LinearAlgebra` целиком (умножение, транспонирование, квадратичная форма, ковариация, собственные числа).
Эконометрика и экономика считают на `Matrix`/`Vector`; `double[,]` принимается неявным преобразованием в
`Matrix`. Симметричные матрицы (XᵀWX, гессианы, ZᵀZ, весовые матрицы ОММ, S₀₀, ковариации активов) не
обращаются, а раскладываются `CholeskyDecomposition`; не положительно определённая — отказ. В ядро добавлены
`Matrix.Gram` (AᵀWA), `Matrix.TransposeMultiply` (AᵀWy), `Matrix.QuadraticForm`; умножение матриц,
транспонирование и `MulMatrOnVectColumn` работают по хранилищу напрямую (те же числа, быстрее).

Гребневые добавки к диагонали «для устойчивости» удалены:

| Место | Было | Стало |
|---|---|---|
| `RegressionOptions.Ridge` (МНК, ВМНК и все регрессии эконометрики) | 1e-10 к диагонали XᵀWX, включая свободный член | 0 по умолчанию; явный гребень не штрафует свободный член; вырожденная матрица регрессоров — `ArgumentException` «проверьте коллинеарность» вместо оценок порядка 10¹⁰ |
| `LimitedDependent` логит, пробит, Пуассон, отрицательная биномиальная | +1e-8 к информационной матрице на каждом шаге Ньютона | без добавки |
| `LimitedDependent` тобит: ковариация из численного гессиана | +1e-10 | без добавки |
| `MultinomialLogit` (conjoint) | +1e-6 к информационной матрице | без добавки; первая итерация с вырожденной матрицей — исключение вместо β = 0 |
| `BlackLitterman`: дисперсия взгляда | не меньше 1e-12 | как есть; нулевая — исключение с именем взгляда |
| `DynamicPanel` (Ареллано — Бонд): весовая матрица ZᵀHZ | +1e-8 | без добавки; оценки сдвинулись на ~1e-10 отн. |
| `QuantileRegression` (IRLS) | +1e-10 к XᵀWX на каждой итерации | без добавки; ошибки бутстрапа сдвинулись до 3e-9 отн. |
| Йохансен и VECM: вспомогательные регрессии | `Ridge = 1e-9` | без гребня; числа совпадают до 1e-12 |
| `DifferenceInDifferences` (TWFE) | `Ridge = 1e-8` | без гребня; оценка сдвинулась на 5.5e-10 отн. |

Молчаливые подмены при необратимой матрице стали видимыми:

| Место | Было | Стало |
|---|---|---|
| `CoxProportionalHazards` в начальной точке | β = 0, ошибки NaN без объяснения | `InvalidOperationException`: ковариаты постоянны, линейно зависимы или событий нет |
| `CoxProportionalHazards`, вырождение на поздней итерации | ошибки по обратной матрице из другой точки β | ошибки NaN и предупреждение в толковании с номером итерации |
| `MultinomialLogit`, вырождение на поздней итерации | то же | то же |
| `HierarchicalReconciliation` (MinT, WLS) при вырожденной SᵀW⁻¹S | молча «снизу вверх», в `Method` — запрошенный метод | исключение с советом выбрать `BottomUp` |
| `BassDiffusion`: вырожденная регрессия начального приближения | молчаливый старт по умолчанию | тот же старт и предупреждение в толковании |
| `BlackLitterman` с не положительно определённой ковариацией | обращалась методом Гаусса | `ArgumentException` |

## 2026-11-28

### Численные методы: Холецкий, корни, РК4, якобиан, ЛМ, матэкспонента, прогонка

У каждого метода один дом. В ядре (`AI.HighLevelFunctions`) — то, что нужно самому ядру:
`RootFinder` (корни и пороги), `NumericalDifferentiation` (производная, градиент, якобиан,
гессиан), `CholeskyDecomposition`. В `AI.ClassicMath` — `RungeKutta.Step`, `LevenbergMarquardt`,
`MatrixUtils.Tridiagonal`, `MatrixUtils.MatrixExponential`. Значения сверены со scipy
(`brentq`, `solve_ivp`, `expm`, `linalg`, `least_squares`, `CubicSpline`).

**Корни.** Метод Брента с критерием по аргументу: `|b − a| ≤ xtol + rtol·|x|`. Прежнее деление
пополам останавливалось по `|f(x)| < точность` и на функции малого масштаба возвращало первую же
середину отрезка. `NumericalEquationSolver.Bisection` и `FindAllRoots` помечены `[Obsolete]` и
считают `RootFinder`; их `tolerance` теперь точность по аргументу.

| Вызов | Было | Стало |
|---|---|---|
| `solve.root(x => 1e-12 * (x - 0.3), from: 0, to: 1)` | 0.5 | 0.3 |
| `solve.roots` | точность зашита (1e-6) | параметр `tolerance`, по умолчанию 1e-10 |
| `InvestmentCriteria.InternalRateOfReturn` потока −1, +15 (доходность 1400 %) | `NaN`: корень искали только на [−90 %; 1000 %] | 14.0; смена знака ищется по сетке ставок от −99 % до 10⁸ % |
| `InternalRateOfReturn` потока с несколькими ставками (−100, 230, −132) | какая попадётся делению пополам | ближайшая к 10 % — 0.10 |
| `ExposureScene`, `DielectricLens` (СВЧ) | деление пополам до 1e-9 / 1e-12 по `|f|` | Брент с той же точностью по аргументу |

Встроенные циклы деления пополам в экономике (LBO, Мертон, лизинг, копула Гумбеля, реальные
опционы), физике (волна Рэлея, сопло, Прандтль — Майер), химии (TMR), нечётком выводе Цукамото,
СВЧ, смеси гауссиан, квантилях распределений и расчёте порядка БИХ-фильтров заменены на
`RootFinder.Boundary` — границу монотонного признака. Результаты прежние с точностью до
последнего разряда.

**Рунге — Кутта.** `RungeKutta.RungeKutta4` считает число шагов заранее и заканчивает ровно в
`finalX`; первая точка сетки — начальное условие.

| Вызов | Было | Стало |
|---|---|---|
| `RungeKutta4((x, y) => y, 0, 1, 1, 0.1)`: последнее значение | 3.0042 = e^1.1 (лишний шаг из-за накопления `x += h`) | 2.71828 = e |
| то же: сетка `X` и значения `Y` | `Y[i]` — решение в точке `X[i] + h`, начального условия в выдаче нет | `Y[i]` — решение в `X[i]`, `X[0]` — начальная точка |
| шаг не делит отрезок (h = 0.3 на [0; 1]) | последняя точка 1.2 | последний шаг укорочен, последняя точка 1.0 |

**Сплайн.** `CubicSplineInterpolator` решает свою систему прогонкой (было — метод Гаусса,
значения те же). `Interpolate` в правом узле возвращает значение в узле; раньше это был
`IndexOutOfRangeException`.

**Холецкий.** `CholeskyDecomposition.Decompose` на матрице, не являющейся положительно
определённой (в том числе численно вырожденной), бросает `InvalidOperationException`.
Для вырожденных «на волос» ковариаций есть `DecomposeRegularized`: сдвиг диагонали применяется
только после неудачи и возвращается в результате. `AI.ClassicMath.MatrixUtils.Cholesky` помечен
`[Obsolete]` и считает канон.

| Вызов | Было | Стало |
|---|---|---|
| `GaussianDistFullCov` с единичной ковариацией: `CulcLogProb(0, 0)` | −1.83787807: к диагонали всегда добавлялось 1e-6 | −1.83787707 = −ln 2π; сдвиг только при вырожденности, величина — в `CovarianceShift` |
| `VectorAutoregression.Fit` при вырожденной ковариации остатков | диагональ молча подрезалась до 1e-10, множитель не относился к исходной матрице | сдвиг в `VarResult.CovarianceShift` и предупреждение в толковании |
| `Cholesky.Decompose` для матрицы с обусловленностью хуже ~10¹⁵ | множитель из шума округления либо исключение — как повезёт | всегда `InvalidOperationException` |

**Численное дифференцирование.** Центральная разность с шагом ∛ε·max(|x|, 1), гессиан — с шагом
⁴√ε; диагональ гессиана считается по трём точкам.

| Вызов | Было | Стало |
|---|---|---|
| `Measurement.Apply`: производная для переноса неопределённости | шаг 1e-6·max(\|x\|, 1) | шаг 6.06e-6·max(\|x\|, 1); отличие в 10-м знаке |
| ковариация коэффициентов отрицательной биномиальной регрессии (`LimitedDependent`) | диагональ гессиана по четырём точкам с шагом 2h, плюс 1e-10 к диагонали | по трём точкам с шагом h, без добавки |
| `BudgetOptimizer`: предельная отдача канала | прирост на 0.1 % затрат (секущая) | производная справа с шагом √ε; отличие до долей процента на крутом участке кривой насыщения |
| `NumericalEquationSolver.NumericalDerivative` | своя формула | `[Obsolete]`, считает `NumericalDifferentiation.Derivative` (значения те же) |

**Левенберг — Марквардт.** Локальный спуск в `AI.Solvers.Chem` (`NonlinearFit.Fit`: кинетика,
порошковая дифрактометрия) — общий `LevenbergMarquardt.Solve` вместо собственной копии; отжиг
перед спуском остался. Найденные параметры совпадают в пределах допуска сходимости;
`Iterations` и `Converged` теперь от общего алгоритма (сходимость по градиенту, шагу и
уменьшению суммы квадратов, а не «демпфирование выросло до 1e12»).

**Прогонка и матричная экспонента** перенесены в `AI.ClassicMath.MatrixUtils` без изменения
значений; `IterativeSolvers.SolveTridiagonal` помечен `[Obsolete]`.

### Метрики: одна R² и метрики ошибок

Коэффициент детерминации, MAE, MSE, RMSE, MAPE, MASE, accuracy и псевдо-R² Макфаддена считаются
в `AI.ClassicMath.AlgorithmAnalysis` (`MetricsForRegression`, `MetricsForClassification`);
значения сверены со scikit-learn и statsmodels.

**R².** `MetricsForRegression.RSquared` = 1 − SSres/SStot. Прежний `MetricsForRegression.R2`
возвращал квадрат корреляции Пирсона; под честным именем это `PearsonSquared`, старое имя
помечено `[Obsolete]` и по-прежнему возвращает квадрат корреляции.

| Вызов | Было | Стало |
|---|---|---|
| оценка прогноза `2y + 10` через `MetricsForRegression.R2` | 1.0 («идеально») | `RSquared` = −78.1; `PearsonSquared` = 1.0 |
| `QsarModel`: R² обучения и Q² перекрёстной проверки | квадрат корреляции факта и прогноза | 1 − SSres/SStot; Q² теперь может быть отрицательным, если модель хуже среднего |
| `ObjectRegressionPipeline.Score` | квадрат корреляции | 1 − SSres/SStot |
| `stat.r2`, `nn.score`, `BassDiffusion.RSquared` при постоянном факте и точном прогнозе | 0 | 1 (правило sklearn; при неточном прогнозе — 0) |

**Ошибки прогноза.** `stat.rmse`, `stat.mae`, `ForecastMetrics.Mae/Rmse/Mase`, RMSE в
`RetentionFitter`, MASE в `ExponentialSmoothing`, `IntermittentDemand`, `ThetaMethod` считают
`MetricsForRegression`. Значения прежние; изменились края.

| Вызов | Было | Стало |
|---|---|---|
| `MetricsForRegression.MAE/MSE/RMSE/MAPE` для рядов разной длины | считалось по длине прогноза либо выход за границу массива | `ArgumentException` |
| `MetricsForRegression.MAPE` при нулевом факте | делитель 1e-100: значение порядка 1e99 | делитель — машинный эпсилон 2.2e-16, как в sklearn: значение порядка 1e15 |
| `MetricsForRegression.MAPE`: описание | «в процентах» | доля (так и считалось); описание исправлено |

**Accuracy.** `ml.score` и `nn.score` (классификация) считают `MetricsForClassification.Accuracy`.
В `nn.score` ответ сети и метка округляются до целого (раньше — сравнение `|ответ − метка| < 0.5`;
отличие только на ответе ровно посередине между классами).

### Ядро: одна описательная статистика, ГСЧ и расстояния

Дисперсия, квантиль, ковариация, корреляция, асимметрия и эксцесс, z-нормировка, min-max,
средние ранги и гистограмма считаются в `AI.Statistics` (`Statistic`, `Quantile`, `StatUtils`),
нормальные случайные числа — `RandomEngine.NextGaussian`, расстояния — `AI.Distances.BaseDist`.
Значения сверены с numpy, scipy и pandas.

**Дисперсия и СКО.** По умолчанию выборочные (делитель n − 1), генеральные — параметром
`population: true`. Считаются в два прохода с поправкой (`StatUtils.MeanAndVariance`).

| Вызов | Было | Стало |
|---|---|---|
| `Matrix.Dispersion()` для 3, 1, 4, 1, 5, 9 | 7.4722 (делитель n) | 8.9667 (n − 1); прежнее — `Dispersion(population: true)` |
| `Matrix.Dispersion()` для 1e9 + 1 … 1e9 + 19 | 256 (формула E[x²] − E[x]² теряет все знаки) | 31.667 |
| дисперсия 200 значений около 1e9 | относительная ошибка 2·10⁻⁹ (один проход) | 2·10⁻¹⁶ |
| `array.Disp()`, `Tensor.Dispersion()` для одного значения | `NaN` | 0 |
| `Tensor.Dispersion()`, `array.Disp()` при `NaN` в данных | `NaN` | `NaN` не входит в расчёт (правило `Statistic.CalcVariance`) |
| среднее (`Vector.Mean`, `Statistic.ExpectedValue`) | накапливалось по одному значению | сумма, делённая на n; отличие в последнем знаке |
| `ZNormalizer` (AI.DataPrepaire): отклонение | делитель n | делитель n − 1 |

**Квантиль и медиана.** Один квантиль — `Quantile.Of` / `Quantile.OfSorted`; по умолчанию тип 7
(линейная интерполяция, как R, NumPy, pandas), остальные восемь типов — параметром `QuantileMethod`.

| Вызов | Было | Стало |
|---|---|---|
| `new Quantile(v).GetQuantile(0.5)` для 1, 2, 3, 4 | 3 (ближайший ранг) | 2.5 |
| `GetQuantile(0.25)` и `(0.75)` для 1 … 11 | 3 и 9 | 3.5 и 8.5 |
| `Quantile.FastQuantile` | ближайший ранг; пустая выборка — исключение | `[Obsolete]`, считает `Quantile.Of`; пустая выборка — `NaN` |
| границы интервала в `exp.compare` | ближайший ранг | тип 7 |
| робастные веса `StlDecomposition`, `BaselineCorrection.EstimateNoise` при чётном числе точек | верхний из двух средних элементов | их полусумма |
| уровень вне [0; 1] в расчётах экономики | индекс молча приводился к краю | `ArgumentOutOfRangeException` |

**Асимметрия и эксцесс.** `Statistic.Skewness` и `Statistic.ExcessKurtosis`: моментные оценки g₁ и
g₂, поправленные G₁ и G₂ — параметром `biasCorrected`. Прежние `Asymmetry()` и `Excess()` делили
момент на n, а отклонение брали с делителем n − 1; они помечены `[Obsolete]` и считают g₁ и g₂.

| Вызов для 3, 1, 4, 1, 5, 9, 2, 6, 5, 3.5 | Было | Стало |
|---|---|---|
| `Asymmetry()` | 0.5410 | 0.6336 (`scipy.stats.skew`) |
| `Excess()` | −0.6936 | −0.1525 (`scipy.stats.kurtosis`) |
| то же для постоянной выборки | 0 | `NaN` (не определено) |
| поправка Корниша — Фишера в `ValueAtRisk` | смешанная оценка | g₁ и g₂; при 250 наблюдениях асимметрия больше на 0.6 % |

**Нормировки.** Правило нулевого разброса одно: постоянные данные переходят в нули.

| Вызов | Было | Стало |
|---|---|---|
| `Vector.Minimax()` постоянного вектора | 0.5 | 0 |
| `Matrix.Minimax()` постоянной матрицы | середина отрезка | 0 (нижняя граница) |
| `Vector.ScaleData`: компонента без разброса | делилась на 1e-10 (шум округления ×10¹⁰) | 0 |
| `ZNormalizer.Transform`: компонента без разброса | делилась на 1e-200 | 0 |
| `MinimaxNomalizer.Transform`: компонента без размаха | делилась на 4.9e-324 | 0 |
| `ZNormalizer.Train` на пустом наборе | `IndexOutOfRangeException` | `ArgumentException` с причиной |

**Корреляция и ковариация.** `stat.corr` считает `Statistic.CorrelationCoefficient`: пары с `NaN`
не входят в расчёт (раньше результат был `NaN`), значение приведено к [−1; 1]. Ковариация на
данных со сдвигом 1e9 точна до 16 знаков (было 2·10⁻¹⁰). Корреляция в копулах при рядах разной
длины даёт `ArgumentException` (раньше считалась по короткому ряду со средними по полным).

**Гистограмма.** `stat.hist` по-прежнему возвращает счётчики; плотность — `density: true`.
Разбиение одно на `stat.hist`, `plot.hist` и `Statistic.Histogramm` — как `numpy.histogram`.

| Вызов | Было | Стало |
|---|---|---|
| `stat.hist(<7, 7, 7>, bins: 4)` | границы 7, 7, 7, 7, 7; счётчики 3, 0, 0, 0 | границы 6.5 … 7.5; счётчики 0, 0, 3, 0 |
| значение ровно на границе интервала | могло попасть в соседний из-за округления | сверяется с самой границей |

**Нормальные случайные числа.** Один генератор — `RandomEngine.NextGaussian` (полярный метод).

| Вызов | Было | Стало |
|---|---|---|
| `math.gauss`, `signal.noise`, шум в `prep`, `Tensor.Randn`, `Init.Normal_` при том же зерне | своя формула Бокса — Мюллера | другая последовательность: общий генератор |
| `RandomEngine.NextGaussian(rng)` при переходе расчёта на другой поток | запас второй величины терялся, последовательность зависела от планировщика | запас хранится при экземпляре `Random`; на одном потоке последовательность прежняя |

**Расстояния.** Формулы — в `BaseDist`: `EuclideanDistance`, `SquaredEuclidean`,
`CosineSimilarity`. `BaseDist.CosDist` возвращал −cos и назван честно: `NegativeCosine`
(старое имя — `[Obsolete]`).

| Вызов | Было | Стало |
|---|---|---|
| `BaseDist.EuclideanDistance`, `SquareEucl` для точек разной размерности | считалось по размерности первой | `ArgumentException` |
| площадь под ROC-кривой (`ScoreMetrics`): совпадающие баллы | совпадением считалась разница меньше 1e-12 | точное равенство |

### Ядро: одна реализация спецфункций и констант

Гамма-функция и её логарифм, неполные гамма- и бета-функции, функция ошибок и факториал
считаются в одном месте — `AI.HighLevelFunctions.SpecialFunctions`; значения сверены с mpmath.
Прежние имена (`FunctionsForEachElements.Gamma/LogGamma/Erf/Erfc/Factorial`,
`StatInference.Erf/Erfc/LogGamma`, `MathUtilsDSP.Factorial`) помечены `[Obsolete]` и вызывают его.

| Вызов | Было | Стало |
|---|---|---|
| `FunctionsForEachElements.LogGamma(1e-8)` | 18.42068074425768 (без формулы отражения, ошибка 3·10⁻¹⁰) | 18.420680738180209 |
| `FunctionsForEachElements.Gamma(6)`, `gamma(6)` в калькуляторе | 120.0000000000003 | 120 |
| `Erf(1e-200)` | 0 | 1.1283791670955126e-200 |
| `FunctionsForEachElements.Factorial(21)` | −4249290049419214848 (переполнение `long`) | `OverflowException`; `SpecialFunctions.Factorial(21)` = 5.109094217170944e19 |
| `factorial(25)` в калькуляторе | мусор от переполнения | 1.5511210043330986e25 |
| `SpecialFunctions.Factorial(171)` | — | `+∞` (граница `double`; для больших `n` — `LogFactorial`) |

**Квантили и хвосты распределений** (`AI.Statistics.StatInference`). Квантили Стьюдента и
хи-квадрат обращают свой хвост делением пополам с относительным критерием; p-значения
считаются через правый хвост (`NormalSf`, `TSf`, `ChiSquaredSf`, `FSf`), а не как `1 − CDF`.
Число степеней свободы — вещественное.

| Вызов | Было | Стало |
|---|---|---|
| `ChiSquaredQuantile(1e-10, 1)` | 3.13e-13 (завышен в 2·10⁷ раз: критерий остановки был абсолютным) | 1.5707963267948968e-20 |
| `TQuantile(1e-10, df)` при `df ≥ 3` | относительная ошибка до 5·10⁻⁷ | до 2·10⁻¹³ |
| `TQuantile(p, df)`, `TCdf`, `ChiSquaredCdf`, `ChiSquaredQuantile` при `df ≤ 0` | считалось как `df = 1` | `NaN` |
| `ZTest(...).PValue` при `|z| = 10` | 0 | 1.52e-23 |
| p-значения эконометрики и экономики (`regress.*`, `ts.*`, `causal.*`, CUPED, Кокс, Каплан — Мейер) ниже 10⁻¹⁶ | 0 | значение хвоста |
| квантиль Стьюдента в t-копуле: `p = 1e-12`, `df = 4.6` | −98.9 (вероятность зажималась в [1e-9, 1 − 1e-9], `df` округлялось до 5) | −597.285 |

**Константы.** Числа фундаментальных констант записаны один раз —
`AI.Units.PhysicalConstants` (числовые значения — во вложенном `Values`), параметры Земли —
`AI.Units.EarthConstants`. Литералы в предметных сборках убраны.

| Где | Было | Стало |
|---|---|---|
| химия: `ElectrochemistryCalculator`, `KineticsCalculator` — газовая постоянная | 8.314 | 8.31446261815324 (+5.6·10⁻⁵) |
| химия: `ElectrochemistryCalculator` — постоянная Фарадея | 96485 | 96485.33212331001 (+3.4·10⁻⁶) |
| химия: `ArrheniusAnalysis`, `ThermalRunaway`, `PolymerProperties` — газовая постоянная | 8.314462618 | 8.31446261815324 (десятый знак) |
| СВЧ: `DielectricHeating` — ε₀ | 8.8541878128e-12 (CODATA 2018) | 8.8541878188e-12 (CODATA 2022) |
| `phys.escape_speed` с радиусом Земли по умолчанию | 6.371e6 м | 6371008.8 м (+1.4·10⁻⁶) |
| химия: `GasLawCalculator` — газовая постоянная в л·атм/(моль·К) | 0.0821 | 0.08205736608… = R / 101325 · 1000 (−5.2·10⁻⁴) |
| СВЧ: `MicrowavePhysics.VacuumPermeability` (глубина скин-слоя, поверхностное сопротивление) | 4π·10⁻⁷ (значение до 2019 года) | 1.25663706127e-6 (CODATA 2022, −1.3·10⁻¹⁰) |

Свои значения оставлены стандартам, у которых число — часть формул: `R* = 8.31432` и радиус
6 356 766 м в стандартной атмосфере 1976 года, 6371 км в рекомендации МСЭ-R P.1812.

### AI.Econometrics: устойчивость VAR, интервалы StateSpace, пропущенные колонки

**Устойчивость VAR.** Максимальный корень считается собственными числами сопровождающей
матрицы (`Eigen.SpectralRadius`), а не степенным методом. Степенной метод со стартом
`(1/n, …, 1/n)` сходился к меньшему корню, когда старт оказывался собственным вектором.

| Модель | Было | Стало |
|---|---|---|
| VAR(1), `A = [[0.675, −0.375], [−0.375, 0.675]]` | `SpectralRadius = 0.300`, `IsStable = true` | `SpectralRadius = 1.050`, `IsStable = false` |
| VAR(2) с комплексной парой корней | `0.7915` | `0.7896` |

В остальных четырёх проверенных моделях (вещественный корень, пара в VAR(1), три ряда,
единичный корень) прежнее значение совпадало с `numpy.linalg.eigvals` до шести знаков.
Сопровождающая матрица доступна как `VectorAutoregression.Companion`.

**Интервалы прогноза StateSpace.** Дисперсия прогноза включает неопределённость последнего
состояния `P_n`; для локального линейного тренда слагаемое наклона считается той же рекурсией
`P = T P T' + Q`, что и фильтр (прежняя формула давала на один член суммы больше). Точечный
прогноз не изменился. Эталон — `statsmodels.tsa.UnobservedComponents`.

| Локальный уровень, `σ²ε = 1.9`, `σ²η = 0.32`, 120 наблюдений | Было | Стало |
|---|---|---|
| полуширина 95 % интервала, шаг 1 | 2.920 | 3.312 |
| полуширина, шаг 4 | 3.495 | 3.829 |

Интервалы `ts.state_space` и `StateSpace.Fit` стали шире: в этом примере на 13 % на первом
шаге и на 10 % на четвёртом.
Новый `StateSpace.Smooth` считает то же при заданных дисперсиях.

**Пропущенные колонки.** `ts.var`, `ts.johansen`, `ts.vecm` без `columns:` берут числовые
колонки таблицы, а про остальные теперь сообщают: поле `skipped` (таблица `column, type, reason`)
и строки в начале `warnings`.

| Вызов на CSV с `;` и десятичной запятой в колонке «выручка» | Было | Стало |
|---|---|---|
| `ts.var(io.read_csv("econ_ru.csv"))` | модель по «затраты» и «штат», о «выручке» ни слова | та же модель; `skipped`: «выручка» — текст, похожий на числа, `table.clean(...)` сделает колонку числовой; «дата» — не ряд |
| то же, числовая колонка одна | «нужны хотя бы два ряда, а найдено 1» | то же сообщение и перечень не взятых колонок с причинами |

Функции `econ.*` принимают векторы и матрицы, а не таблицы: колонок они не выбирают и не пропускают.

### AI.Script: песочница проверяет реальный путь

`WorkspaceSandbox` сверяет расположение файла на диске, а не строку пути. Символическая ссылка
или точка соединения (junction) внутри рабочей папки, ведущая наружу, больше не проходит.

| Вызов (в рабочей папке `link` — junction на чужую папку) | Было | Стало |
|---|---|---|
| `io.read_text("link/secret.txt")` | содержимое чужого файла | отказ `AIS3410`: путь проходит через ссылку, которая ведёт наружу |
| `io.write_text("x", "link/new.txt")` | файл создан в чужой папке | отказ `AIS3410`, снаружи ничего не создано |
| `io.ls("link")` | список чужих файлов | отказ `AIS3410` |
| `data.tables("link/secret.db")` | таблицы чужой базы | отказ `AIS3410` |
| `io.exists("link/secret.txt")` | `true` | `false` |
| `io.read_text("NUL")` | отказ «путь выходит за рабочую папку» | отказ «имя устройства системы» |

Ссылки, ведущие внутрь рабочей папки, работают как раньше. Файл-ссылка наружу в `io.ls` и
`io.files` не показывается.

Хосту: корень `WorkspaceSandbox` с приставкой `\\?\` принимается и приводится к обычному виду.
Своё дисковое хранилище проверяется теми же `ScriptRealPath.Of` и `ScriptRealPath.IsInside`.
