# 02 - Module boundaries و الـ transaction المشتركة

## المشكلة

النظام مقسوم لـ 5 موديولات: Identity و Accounts و Ledger و Transfers و Audit.

كل موديول إله جداوله لحاله، بـ schema لحاله. وممنوع أي موديول يقرأ جداول موديول ثاني.

بس التحويل الواحد بيلمس كذا موديول مع بعض:

- Transfers بيكتب التحويل.
- Ledger بيكتب القيد وبيعدّل الرصيدين.
- Audit بيكتب سجل التدقيق.

لو واحد منهم نجح والثاني فشل، صار عندي فلوس طالعة من حساب وما في تحويل، أو تحويل `Completed` وما في قيد. هاي أخطر غلطة ببنك.

فبدي شي واحد بيخلي الكل ينجح مع بعض أو يفشل مع بعض، وبنفس الوقت ما يخرب الحدود بين الموديولات.

## رحلة الطلب

1. الـ endpoint بيستلم طلب التحويل، وبيسلّمه للـ handler تبع Transfers.

2. الـ handler بيفتح وحدة شغل وحدة. اسمها:

    `IUnitOfWork.ExecuteAsync`

3. هاي بتفتح اتصال واحد مع PostgreSQL و transaction وحدة، وبتحطهم بـ:

    `DbSession`

4. Transfers ما بيلمس جداول Ledger. بيحكي معه من خلال الـ contract تبعه بس:

    `ILedgerPosting.PostEntryAsync`

5. Ledger بيستخدم الـ `DbContext` تبعه هو، بس على نفس الاتصال ونفس الـ transaction.

6. لما الكل يخلص، `ExecuteAsync` بيعمل `Commit` مرة وحدة. لو صار أي خطأ بالنص، بيعمل `Rollback` وما بينكتب ولا سطر.

## القرارات

**ليش مش `DbContext` واحد كبير لكل النظام؟**

كان أسهل، بس كل موديول بيصير يشوف جداول الكل. الحدود بتختفي، وبعد شهرين كل شي بيصير مربوط بكل شي.

**ليش مش `TransactionScope`؟**

كل موديول بيفتح اتصال لحاله، و .NET بيحاول يعمل distributed transaction بين اتصالين. هاد بطيء، وبيحتاج إعداد خاص بـ PostgreSQL، وبيمشي مخفي جوّا الـ async فصعب تلاقي الغلط.

**ليش ما في foreign key بين الـ schemas؟**

عشان كل موديول يضل قابل للفصل. الربط بين الموديولات بيكون بالـ ID بس، والكود جوّا نفس الـ transaction هو اللي بيضمن الصحة. والـ reconciliation بالليل بيتأكد.

**مين بيعمل Commit؟**

بس أول handler، اللي استلم الطلب. دوال الـ contract زي `PostEntryAsync` ما بتعمل Commit أبداً، وبترمي خطأ إذا ما في transaction مفتوحة.

**مين بيحرس الحدود؟**

اختبار اسمه:

`ModuleBoundaryTests`

بيقرأ ملفات الـ `.csproj`، وبيفشل إذا موديول عمل reference لموديول ثاني مباشرة بدل الـ `.Contracts` تبعه.

## الفخ

لو handler عمل `SaveChangesAsync` برّا `IUnitOfWork`، الـ `DbContext` بيعمل transaction لحاله وبيعمل Commit لحاله.

الكود بيشتغل، والاختبار العادي بينجح. بس لو صار خطأ بعدها، نص الشغل بيكون انكتب.

عشان هيك دوال الـ contract بتتأكد إنه في transaction مفتوحة، وإذا لا بترمي خطأ بدل ما تكمّل بصمت.

## سؤال المقابلة

**In a modular monolith, how do you keep one business operation atomic across modules without breaking the boundaries?**

كل موديول إله schema و `DbContext` لحاله، وما بيحكي مع غيره إلا من خلال الـ contracts.

بس كل الـ DbContexts بتشتغل على نفس الاتصال ونفس الـ transaction، عن طريق `DbSession` مشترك.

الـ handler الأول هو الوحيد اللي بيعمل Commit، فإما الكل بينكتب أو ولا شي.

ما بستخدم distributed transaction، لأنه كله بنفس قاعدة البيانات. والـ saga بخليها للأشياء اللي برّا النظام، زي البنك الخارجي.

واختبارات الـ architecture بتمنع أي حدا يكسر الحدود بالغلط.
