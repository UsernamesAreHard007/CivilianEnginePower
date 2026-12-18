using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using AuroraPatch;
using HarmonyLib;

// =====================================================================================
//  CivilianEnginePower  (Aurora C# 3.3.1)
//
//  Locks the engines that civilian shipping lines design for their ships to a 50% power modifier, however many
//  "Minimum Engine Power Modifier" technologies you have researched.
//
//  THE PROBLEM
//    Civilian engines always use the LOWEST power modifier your race can design: the value of the "Minimum Engine Power
//    Modifier" technology (x0.5 to start with, then x0.4, x0.3, x0.25, x0.2, x0.15 and x0.1 as you research them). A lower
//    modifier means a slower engine, so every minimum-power technology you research makes your civilian shipping slower.
//    Shipping lines are paid by distance, so slower ships earn less, and they are less useful to you as well. They are
//    always given the slowest engine, which cannot be the one that earns them the most.
//
//  HOW THE GAME DOES IT  (traced from 3.3.1; the names are shown only as examples, the mod finds everything itself)
//    A shipping line designs its ships in aj.cj(shippingLine, ...), which builds a ship engine with the game's general engine
//    builder a3.a6(race, techA, techB, techC, DECIMAL POWER MODIFIER, DECIMAL SIZE, textbox, textbox, shippingLine, bool).
//    The power modifier it passes is the value of the race's "Minimum Engine Power Modifier" tech (tech type 198). The
//    engine builder marks an engine commercial when its size is at least 25 and its power modifier is at most 0.5, and
//    names it "<line> P<power> Civilian Drive" when a shipping line was supplied.
//
//  WHAT THE MOD DOES
//    One small edit at the very top of the engine builder:   if (shippingLine != null) powerModifier = 0.5;
//    So only civilian designs are touched. Player designs, NPR designs and the engine designer window all pass no shipping
//    line, so they are unchanged. The modifier is set before the builder uses it for anything (engine power, fuel use, the
//    commercial test, the name), so everything stays consistent.
//
//  WHAT IT DOES NOT DO
//    It changes the ships shipping lines design FROM NOW ON (when a line is founded, expands, or replaces an old vessel
//    with a newer one). Ships that already exist keep their current engines until they are replaced.
// =====================================================================================

namespace CivilianEnginePowerMod
{
    // AuroraPatch derives Patch.Name from GetType().Name and Patch.Folder from
    // <AuroraDir>\Patches\<Name>, so this class name must match the deploy folder.
    public class CivilianEnginePower : AuroraPatch.Patch
    {
        public override string Description =>
            "Civilian shipping lines always design their ships with a 50% engine power modifier, instead of the lowest " +
            "modifier you have researched, so researching Minimum Engine Power technologies no longer makes civilians slower.";

        public override IEnumerable<string> Dependencies => new List<string>();

        protected override void Loaded(Harmony harmony)
        {
            CivilianPower.LogInfo = delegate (string s) { LogInfo(s); };
            CivilianPower.LogError = delegate (string s) { LogError(s); };

            string problem;
            MethodBase builder = CivilianPower.Resolve(AuroraAssembly, out problem);
            if (builder == null)
            {
                LogError("[CivilianEnginePower] NOT applied (Aurora checksum '" + AuroraChecksum + "'): " + problem);
                return;
            }

            harmony.Patch(builder, null, null, new HarmonyMethod(typeof(CivilianPower).GetMethod(
                nameof(CivilianPower.EngineBuilderTranspiler), BindingFlags.Static | BindingFlags.Public)));

            LogInfo("[CivilianEnginePower] Active on " + builder.DeclaringType.Name + "." + builder.Name +
                    " (the engine builder). Civilian shipping lines now design their engines at power modifier x" +
                    CivilianPower.CivilianPowerModifier.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                    ", whatever Minimum Engine Power Modifier you have researched. Player and NPR designs are unchanged.");
        }
    }

    public static class CivilianPower
    {
        // ------------------------------------------------------------------ setting

        /// <summary>
        /// The power modifier civilian shipping lines design their engines with. 0.5 = 50%.
        /// Keep it at or below 0.5: the game only treats an engine as a commercial (civilian) engine when its modifier is
        /// at most 0.5 (and its size at least 25), so a higher value would stop civilian engines being recognised.
        /// </summary>
        public static readonly decimal CivilianPowerModifier = 0.5m;

        public static Action<string> LogInfo;
        public static Action<string> LogError;

        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private const string CivilianDriveText = " Civilian Drive";

        // ------------------------------------------------------------------ find + verify

        public static MethodBase Resolve(Assembly aurora, out string problem)
        {
            problem = null;
            try
            {
                if (CivilianPowerModifier <= 0m || CivilianPowerModifier > 0.5m)
                    throw new Exception("CivilianPowerModifier is " + CivilianPowerModifier + "; it must be above 0 and no more than 0.5, or the game would " +
                                        "stop recognising civilian engines as commercial engines.");

                Type[] types;
                try { types = aurora.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

                // The engine builder: the only method that writes " Civilian Drive" into an engine's name.
                var found = new List<MethodInfo>();
                foreach (Type type in types)
                {
                    MethodInfo[] methods;
                    try { methods = type.GetMethods(Inst); } catch { continue; }
                    foreach (MethodInfo m in methods)
                    {
                        if (m.ReturnType == typeof(void) || m.GetParameters().Length < 3) continue;
                        byte[] il = IlOf(m);
                        if (il != null && UsesString(m, il, CivilianDriveText)) found.Add(m);
                    }
                }
                if (found.Count != 1)
                    throw new Exception("expected exactly one engine builder (the method that names engines \"<line> P<power>" + CivilianDriveText +
                                        "\"), found " + found.Count + ".");

                Analyze(PatchProcessor.GetOriginalInstructions(found[0]).ToList(), found[0]);
                return found[0];
            }
            catch (Exception e)
            {
                problem = e.Message;
                return null;
            }
        }

        private static byte[] IlOf(MethodBase m)
        {
            try { MethodBody b = m.GetMethodBody(); return b == null ? null : b.GetILAsByteArray(); }
            catch { return null; }
        }

        private static bool UsesString(MethodBase method, byte[] il, string text)
        {
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x72 || il[i + 4] != 0x70) continue;      // ldstr <user-string token>
                try { if (method.Module.ResolveString(BitConverter.ToInt32(il, i + 1)) == text) return true; }
                catch (Exception) { /* operand bytes of another instruction */ }
            }
            return false;
        }

        // ------------------------------------------------------------------ analysis of the builder's code

        private sealed class Analysis
        {
            public int ModifierArg;      // the power-modifier parameter's argument index
            public int LineArg;          // the shipping-line parameter's argument index
        }

        private static bool IsLoadArg(CodeInstruction c)
        {
            OpCode o = c.opcode;
            return o == OpCodes.Ldarg_0 || o == OpCodes.Ldarg_1 || o == OpCodes.Ldarg_2 || o == OpCodes.Ldarg_3 || o == OpCodes.Ldarg_S || o == OpCodes.Ldarg;
        }

        private static int ArgIndex(CodeInstruction c)
        {
            if (c.opcode == OpCodes.Ldarg_0) return 0;
            if (c.opcode == OpCodes.Ldarg_1) return 1;
            if (c.opcode == OpCodes.Ldarg_2) return 2;
            if (c.opcode == OpCodes.Ldarg_3) return 3;
            return Convert.ToInt32(c.operand);
        }

        private static bool IsDecimalCall(CodeInstruction c, string name)
        {
            MethodInfo m = (c.opcode == OpCodes.Call || c.opcode == OpCodes.Callvirt) ? c.operand as MethodInfo : null;
            return m != null && m.DeclaringType == typeof(decimal) && m.Name == name;
        }

        /// <summary>
        /// Works out which parameter is which from how the builder uses them, with nothing assumed about names or positions:
        ///   power modifier :  ldarg X ; ldc.i4.5 ; 0 ; 0 ; 0 ; 1 ; newobj Decimal(5,0,0,false,1) ; op_LessThanOrEqual   (modifier &lt;= 0.5)
        ///   size           :  ldarg Y ; ldc.i4.s 25 ; newobj Decimal(25) ; op_GreaterThanOrEqual                        (size &gt;= 25)
        ///   shipping line  :  ldarg Z ; ldfld &lt;string&gt;  shortly before  ldstr " Civilian Drive"
        /// The first two together are the game's "is this a commercial engine" test, which is what makes the modifier identifiable.
        /// </summary>
        private static Analysis Analyze(List<CodeInstruction> code, MethodInfo method)
        {
            var a = new Analysis();
            ParameterInfo[] ps = method.GetParameters();
            int shift = method.IsStatic ? 0 : 1;          // argument index = parameter position + 1 for instance methods

            // the modifier (<= 0.5 test)
            var modifierArgs = new HashSet<int>();
            for (int i = 0; i + 7 < code.Count; i++)
            {
                if (!IsLoadArg(code[i])) continue;
                if (code[i + 1].opcode == OpCodes.Ldc_I4_5 && code[i + 2].opcode == OpCodes.Ldc_I4_0 && code[i + 3].opcode == OpCodes.Ldc_I4_0 &&
                    code[i + 4].opcode == OpCodes.Ldc_I4_0 && code[i + 5].opcode == OpCodes.Ldc_I4_1 &&
                    code[i + 6].opcode == OpCodes.Newobj && IsDecimalCall(code[i + 7], "op_LessThanOrEqual"))
                    modifierArgs.Add(ArgIndex(code[i]));
            }
            if (modifierArgs.Count != 1) throw new Exception("could not identify the power-modifier parameter (found " + modifierArgs.Count + " candidates for the 'modifier <= 0.5' test).");
            a.ModifierArg = modifierArgs.First();

            // the size (>= 25 test) - a cross-check that this really is the commercial-engine test
            var sizeArgs = new HashSet<int>();
            for (int i = 0; i + 3 < code.Count; i++)
                if (IsLoadArg(code[i]) && code[i + 1].opcode == OpCodes.Ldc_I4_S && Convert.ToInt32(code[i + 1].operand) == 25 &&
                    code[i + 2].opcode == OpCodes.Newobj && IsDecimalCall(code[i + 3], "op_GreaterThanOrEqual"))
                    sizeArgs.Add(ArgIndex(code[i]));
            if (sizeArgs.Count != 1 || sizeArgs.Contains(a.ModifierArg))
                throw new Exception("the commercial-engine test (size >= 25 and modifier <= 0.5) was not found as expected.");

            // the shipping line (read just before " Civilian Drive" is written)
            int label = -1;
            for (int i = 0; i < code.Count; i++)
                if (code[i].opcode == OpCodes.Ldstr && (code[i].operand as string) == CivilianDriveText) { label = i; break; }
            if (label < 0) throw new Exception("the \"" + CivilianDriveText + "\" text was not found in the engine builder.");
            var lineArgs = new HashSet<int>();
            for (int i = Math.Max(0, label - 14); i + 1 < label; i++)
                if (IsLoadArg(code[i]) && code[i + 1].opcode == OpCodes.Ldfld && (code[i + 1].operand as FieldInfo) != null &&
                    ((FieldInfo)code[i + 1].operand).FieldType == typeof(string))
                    lineArgs.Add(ArgIndex(code[i]));
            if (lineArgs.Count != 1) throw new Exception("could not identify the shipping-line parameter (found " + lineArgs.Count + " candidates).");
            a.LineArg = lineArgs.First();

            // type checks on the three parameters
            Func<int, Type> typeOf = idx => idx - shift >= 0 && idx - shift < ps.Length ? ps[idx - shift].ParameterType : null;
            if (typeOf(a.ModifierArg) != typeof(decimal)) throw new Exception("the power-modifier parameter is not a decimal.");
            Type lineType = typeOf(a.LineArg);
            if (lineType == null || !lineType.IsClass || lineType == typeof(string))
                throw new Exception("the shipping-line parameter is not a class reference.");
            if (a.ModifierArg > 255 || a.LineArg > 255) throw new Exception("unexpected argument index.");
            return a;
        }

        // ------------------------------------------------------------------ the transpiler

        public static IEnumerable<CodeInstruction> EngineBuilderTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase original)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            Analysis a = Analyze(code, (MethodInfo)original);
            MethodInfo adjust = typeof(CivilianPower).GetMethod(nameof(AdjustModifier), BindingFlags.Static | BindingFlags.Public);

            // Prologue, run before anything else in the builder:
            //     if (shippingLine == null) goto skip;
            //     powerModifier = AdjustModifier(powerModifier);
            //   skip: <original first instruction>
            Label skip = generator.DefineLabel();
            CodeInstruction firstOriginal = code[0];
            var prologue = new List<CodeInstruction>
            {
                new CodeInstruction(OpCodes.Ldarg_S, (byte)a.LineArg),
                new CodeInstruction(OpCodes.Brfalse, skip),
                new CodeInstruction(OpCodes.Ldarg_S, (byte)a.ModifierArg),
                new CodeInstruction(OpCodes.Call, adjust),
                new CodeInstruction(OpCodes.Starg_S, (byte)a.ModifierArg),
            };
            // anything that jumped to the first instruction must now land on the prologue
            prologue[0].labels.AddRange(firstOriginal.labels);
            firstOriginal.labels.Clear();
            firstOriginal.labels.Add(skip);
            code.InsertRange(0, prologue);
            return code;
        }

        // ------------------------------------------------------------------ runtime

        private static int _logged;

        /// <summary>Called with the power modifier a shipping line is about to design an engine with (the race's research-driven
        /// minimum). Returns the locked value.</summary>
        public static decimal AdjustModifier(decimal requested)
        {
            decimal locked = CivilianPowerModifier;
            try
            {
                if (requested != locked && LogInfo != null && _logged < 25)
                {
                    _logged++;
                    LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "[CivilianEnginePower] A shipping line is designing a civilian engine: power modifier x{0:0.###} (your research) -> x{1:0.###}.{2}",
                        requested, locked, _logged == 25 ? " (further changes are not logged)" : ""));
                }
            }
            catch (Exception) { /* logging must never affect the game */ }
            return locked;
        }
    }
}
