using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Linq;





namespace DuctConnection
{
    [Transaction(TransactionMode.Manual)]
    public class DuctConnection : IExternalCommand
    {
        public static List<(Connector connector, XYZ origin, XYZ direct, double radius)> GetInforDuctAccessories(UIDocument UiDoc)
        {
            var Doc = UiDoc.Document;
            var uiview = UiDoc.GetOpenUIViews().FirstOrDefault(v => v.ViewId == UiDoc.ActiveView.Id);
            Reference referenceConnect = null;
            try
            {
                referenceConnect = UiDoc.Selection.PickObject(ObjectType.Element, new MyISelectionFilter(x => x is FamilyInstance), "Select a duct to connect");
            }
            catch { }
            if (referenceConnect == null)
            {
                return null;
            }
            var globalpoint = referenceConnect.GlobalPoint;
            var firstconnect = Doc.GetElement(referenceConnect) as FamilyInstance;
            var firstconnectors = firstconnect.MEPModel.ConnectorManager.Connectors;
            List<(Connector connector, XYZ origin, XYZ direct, double radius)> result = new List<(Connector connector, XYZ origin, XYZ direct, double radius)>();

            foreach (Connector connector in firstconnectors)
            {
                var origin = connector.Origin;
                var direction = connector.CoordinateSystem.BasisZ;
                var radius = connector.Radius;
                var flow = connector.AssignedFlowDirection;
                if (flow == FlowDirectionType.In) continue;

                var value = (connector, origin, direction, radius);
                result.Add(value);
            }

            return result;
        }
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication uiapp = commandData.Application;
            UIDocument uidoc = uiapp.ActiveUIDocument;
            Autodesk.Revit.ApplicationServices.Application app = uiapp.Application;
            Document doc = uidoc.Document;
            Selection sel = uidoc.Selection;
            var view = uidoc.ActiveView; var vo = view.Origin; var vd = view.ViewDirection; var vr = view.RightDirection; var vu = view.UpDirection;

            var airTerminals = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_DuctTerminal)
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>()
                .ToList();

            #region step one
            // 1) Collect once (keep ElementId with each line so we can remove/delete later)
            List<(Connector connector, XYZ origin, XYZ direct, double radius)> results = GetInforDuctAccessories(uidoc);
            var plane = Plane.CreateByNormalAndOrigin(new XYZ(0, 0, 1), new XYZ(0, 0, results.FirstOrDefault().origin.Z));           
            var lineExtend = 20;

            var numberConnOfDuct        = results.Count;
            var numberConnOfAirTerminal = airTerminals.Count;
            //Line into Air
            var CrossAirLines = new List<(Line lineup, Line lineright)>();
            var LineFromAirTerminal = new List<Line>();
            foreach (var airTerminal in airTerminals)
            {
                
                var (connector, origin, direct, radius) = DuctUltis.InForConnector(airTerminal);
                var line = Line.CreateBound(origin, origin + direct * lineExtend);
                // Check if the line intersects with the plane
                var intersetion = DuctUltis.IntersectBetweenPlaneAndLine(plane, line, 0.001, out XYZ intersectionPoint, out double parameter);
               
                if (intersetion == DuctUltis.PlaneLineIntersectionResult.Overlap)
                {
                    // If the line intersects with the plane, create a new detail curve
                    var point = intersectionPoint;
                    var upDir = new XYZ(1, 0, 0); var rightDir = new XYZ(0, 1, 0);
                    var upLine = Line.CreateBound(point - upDir * lineExtend, point + upDir * lineExtend);
                    var rightLine = Line.CreateBound(point - rightDir * lineExtend, point + rightDir * lineExtend);
                    var lineCreateAir = Line.CreateBound(origin, point);
                    LineFromAirTerminal.Add(lineCreateAir);
                    CrossAirLines.Add((rightLine, upLine));
                }
            }
            ///Line out from Duct
            var ConnLines = new List<Line>();
            foreach (var result in results)
            {
                var value = result;
                var origin = value.origin;
                var direction = value.direct;
                var lineAirbox = Line.CreateBound(origin, origin + direction * 1000);          
                ConnLines.Add((lineAirbox));
            }
            
            #endregion
            var minLine = Math.Min(numberConnOfDuct, numberConnOfAirTerminal);

            var IntersectedLines = new List<(Line, Line)>();
            
            if(numberConnOfDuct > numberConnOfAirTerminal)
            {
                var connUsed = new HashSet<int>();
                var airUsed = new HashSet<int>();
                for (int staIdx = 0; staIdx < ConnLines.Count; staIdx++)
                {
                    if (connUsed.Contains(staIdx)) continue;
                    var ConnLine = ConnLines[staIdx];

                    for (int i = 0; i < CrossAirLines.Count; i++)
                    {
                        var CrossAirLine = CrossAirLines[i];
                        var check = LineLineIntersetLine(CrossAirLine, ConnLine);
                        if (check)
                        {
                            var rs = CreateLineLineWithLine(CrossAirLine, ConnLine);
                            if (rs.conn == null || rs.air == null) continue;
                            connUsed.Add(staIdx);
                            airUsed.Add(i);
                            IntersectedLines.Add(rs);
                        }
                    }
                    if (airUsed.Count == minLine && connUsed.Count == minLine)
                    {
                        break;
                    }
                }
            }
                       
            if(numberConnOfDuct <= numberConnOfAirTerminal)
            {
                var connUsed = new HashSet<int>();
                var airUsed = new HashSet<int>();
                for (int staIdx = 0; staIdx < CrossAirLines.Count; staIdx++)
                {
                    if (connUsed.Contains(staIdx)) continue;
                    var CrossAirLine = CrossAirLines[staIdx];

                    for (int i = 0; i < ConnLines.Count; i++)
                    {
                        var ConnLine = ConnLines[i];
                        var check = LineLineIntersetLine(CrossAirLine, ConnLine);
                        if (check)
                        {
                            var rs = CreateLineLineWithLine(CrossAirLine, ConnLine);
                            if (rs.conn == null || rs.air == null) continue;
                            connUsed.Add(staIdx);
                            airUsed.Add(i);
                            IntersectedLines.Add(rs);
                        }
                    }
                    if (airUsed.Count == minLine && connUsed.Count == minLine)
                    {
                        break;
                    }
                }
            }
            int count = minLine;
            var combinations = Combinations(IntersectedLines, count);

            var listCreate = new List<(Line, Line)>();
            string msb = "";
   
            foreach (var combination in combinations.ToList())
            {
                var founded = false;
                //if (combination.Count != count) continue;
                var check = ListLineLineIntersection(combination);
                if (check == true) continue;

                foreach (var sub in combination)
                {
                    listCreate.Add(sub);
                    founded = true;
                    
                }
                if(founded) break;
            }
            TaskDialog.Show("Information",$"There are {combinations.ToList().Count} combinations to place RoundDucts.");
            //listCreate.AddRange(LineFromAirTerminal);
            var createDucts = new List<Line>();
            createDucts.AddRange(listCreate.Select(x=>x.Item1).ToList());
            createDucts.AddRange(listCreate.Select(x => x.Item2).ToList());
            createDucts.AddRange(LineFromAirTerminal);


            //CreateLineLine(doc, listCreate);
            using (TransactionGroup transs = new TransactionGroup(doc, "Place Duct"))
            {
                //ElementType to create Ducts
                var ducttypes = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_DuctCurves).WhereElementIsElementType().Where(x => x.Name == "Taps / Short Radius").FirstOrDefault();

                var systemType = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_DuctSystem).WhereElementIsElementType().Cast<MechanicalSystemType>().FirstOrDefault();

                var level = doc.GetElement(doc.ActiveView.GenLevel.Id) as Level;

                List<Duct> ducts = new List<Duct>();
                transs.Start();
                using (var ttr = new Transaction(doc, "Create Ducts"))
                {
                    ttr.Start();

                    foreach (var line in createDucts)
                    {
                        if(line == null) continue;
                        var MEPCurve = DuctUltis.LineToMEPCurve(line);

                        var radius = UnitUtils.ConvertToInternalUnits(75, UnitTypeId.Millimeters);
                        var duct = Duct.Create(doc, systemType.Id, ducttypes.Id, level.Id, MEPCurve.Item1, MEPCurve.Item2);
                        var ductara = duct.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                        if (Math.Abs(duct.Diameter - radius * 2) < 0.001) continue;
                        ductara.Set(radius * 2);
                        ducts.Add((duct));
                    }
                    ttr.Commit();
                }
                using (var ttr = new Transaction(doc, "Create Elbow"))
                {
                    ttr.Start();
                    var pairs = DuctUltis.GroupTwoDucts(ducts);
                    foreach (var pair in pairs)
                    {
                        if (pair.Item1 == null || pair.Item2 == null) continue;
                        doc.Create.NewElbowFitting(pair.Item1, pair.Item2);
                    }
                    ttr.Commit();
                }
                transs.Assimilate();
            }
            return Result.Succeeded;
        }
        static IEnumerable<List<T>> Combinations<T>(IList<T> a, int k)
        {
            IEnumerable<List<T>> Dfs(int start, int taken, List<T> cur)
            {
                if (taken == k)
                {
                    yield return new List<T>(cur);
                    yield break;
                }

                // ensure enough items remain to complete a size-k combo
                for (int i = start; i <= a.Count - (k - taken); i++)
                {
                    cur.Add(a[i]);
                    foreach (var combo in Dfs(i + 1, taken + 1, cur))
                        yield return combo;
                    cur.RemoveAt(cur.Count - 1);
                }
            }

            return Dfs(0, 0, new List<T>());
        }
        public static bool ListLineLineIntersection(List<(Line, Line)> values)
        {
            for (int i = 0; i < values.Count; i++)
            {
                var basevalue = values[i];
                for (int j = i + 1; j < values.Count; j++)
                {
                    var testvalue = values[j];                    
                    var check = LineLineInterset(basevalue, testvalue);
                    if (check) return true;

                }
            }
            return false; // nothing intersected
        }
        public static bool LineLineInterset((Line, Line) l1, (Line, Line) l2)
        {
            var check = CurvesIntersect(l1.Item1, l2.Item1) || CurvesIntersect(l1.Item2, l2.Item1) ||
                        CurvesIntersect(l1.Item1, l2.Item2) || CurvesIntersect(l1.Item2, l2.Item2)
                        ;
            if (check) return true;
            else return false;

        }
        public static bool LineLineIntersetLine((Line, Line) l1, Line l2)
        {
            bool check = CurvesIntersect(l1.Item1, l2) || CurvesIntersect(l1.Item2, l2);                       
            return check;
        }
        public static (Line conn, Line air) CreateLineLineWithLine ((Line right, Line up) air, Line conn)
        {
        
            
            var resultArray = new IntersectionResultArray();
            var airR = air.right;
            var airU = air.up;
            Line connLine = null;
            Line airLine = null;
            var intersect = conn.Intersect(airR, out resultArray );
            if(intersect == SetComparisonResult.Overlap)
            {
                var resultPoint = resultArray.get_Item(0).XYZPoint;
                connLine = Line.CreateBound(conn.GetEndPoint(0), resultPoint);
                var compute = airR.Evaluate(0.5, true);
                airLine = Line.CreateBound(resultPoint,compute );
            }
            intersect = conn.Intersect(airU, out resultArray);
            if (intersect == SetComparisonResult.Overlap)
            {
                var resultPoint = resultArray.get_Item(0).XYZPoint;
                connLine = Line.CreateBound(conn.GetEndPoint(0), resultPoint);
                var compute = airU.Evaluate(0.5,true);
                airLine = Line.CreateBound(resultPoint, compute);
            }
            
            return (connLine,airLine);
        }
        private static bool CurvesIntersect(Curve a, Curve b)
        {
            var res = a.Intersect(b);

            // Any non-disjoint relation counts as an intersection
            if (res == SetComparisonResult.Overlap || res == SetComparisonResult.Equal)
                return true;
            else if (
                res == SetComparisonResult.Subset ||
                res == SetComparisonResult.Disjoint ||
                res == SetComparisonResult.Superset)
                return false;
            else return false;
        }
    }
}
