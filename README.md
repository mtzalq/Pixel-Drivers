# Pixel Drivers — الكود

## إزاي تفتحه في Visual Studio
1. افتح `PixelDrivers.sln` بدبل كليك.
2. أول مرة بس: Visual Studio هيحمّل OpenTK من NuGet لوحده (محتاج نت).
3. دوس **F5**.

لازم تكون منزّل **.NET 8 SDK** وعندك وورك لود «.NET desktop development».
لو عندك .NET 6 بس، غيّر سطر واحد في `PixelDrivers/PixelDrivers.csproj`:
`<TargetFramework>net6.0</TargetFramework>`

## التحكم
- **Esc** — يقفل.

## إيه اللي شغال دلوقتي
- نافذة OpenGL 3.3 core عن طريق OpenTK.
- شادرين: `Shaders/basic.vert` و `Shaders/basic.frag`.
- المدينة كاملة: ٩ بلوكات، طريقين أفقيين وطريقين رأسيين، أرصفة، خطوط حارات، خطوط مشاة، مبانٍ.
- ١٥ عربية بتتحرك بسرعات مختلفة، بتلف مع اتجاه الطريق، وبتحترم المسافة من اللي قدامها.
- إشارات مرور بدورة ٢٠ ثانية (٨ أخضر شرق-غرب، ٢ أصفر، ٨ أخضر شمال-جنوب، ٢ أصفر).
- العربية بتقف قبل خط المشاة لو إشارتها مش خضرا، وبتكمل لما تبقى خضرا.

## إيه اللي لسه ناقص (حسب خطة الـ١٣ يوم)
- المشاة (يوم ٧).
- لوحة الإحصاءات ورسم النصوص (يوم ٨).
- ظل السحاب (يوم ٩).
- التحكم من الكيبورد: إيقاف، سرعة، إضافة عربية، تبديل إشارة (يوم ١٠).

## فين تعدّل إيه
| عايز تغيّر | الملف |
|---|---|
| ألوان المشهد كلها | `Scene/Palette.cs` |
| شكل المدينة، الطرق، المباني | `Scene/City.cs` |
| سلوك العربية والإشارة | `Scene/Car.cs` و `Scene/SignalClock.cs` |
| الشيدرز | `Shaders/basic.vert` و `.frag` |
| حلقة الرسم والتحكم | `MainWindow.cs` |

## النقطة اللي بتتسأل في المناقشة
كل تحويل بيحصل **جوّه الـVertex Shader**:

```glsl
gl_Position = uProjection * uView * uModel * vec4(aPos, 0.0, 1.0);
```

والمصفوفة `uModel` بتتبني في C# لكل عربية:

```csharp
Matrix4.CreateScale(Length) * Matrix4.CreateRotationZ(Angle) * Matrix4.CreateTranslation(X, Y, 0f)
```

يعني: تكبير ← دوران ← انتقال، بالترتيب ده. والعربية بترسم مرة واحدة في مكانها الأصلي، وكل نسخة على الشاشة هي نفس الـmesh بمصفوفة مختلفة.

## ملاحظات
- `ShapeBatch` هو طبقة الرسم: `AddLine` و `AddCircle` و `AddEllipse` مكتوبين بإيدينا فوق `GL_TRIANGLES`.
- المشهد كله بيترسم بـ`GL_TRIANGLES` — حتى الدواير — عشان يبقى فيه draw call واحد لكل طبقة.
