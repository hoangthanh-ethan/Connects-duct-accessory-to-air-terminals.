using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DuctConnection
{
    public class DuctUltis
    {
        public static List<(Connector, Connector)> GroupTwoDucts(List<Duct> ducts)
        {
            List<(Connector, Connector)> values = new List<(Connector, Connector)>();
            //var groupUsed = new HashSet<int>(); //used to keep track of which curves have been added to a group
            var n = ducts.Count;
            for (int startIdx = 0; startIdx < n; startIdx++)
            {
                var basevalue = ducts[startIdx];

                for (int i = startIdx + 1; i < n; i++)
                {
                    var testvalue = ducts[i];
                    //if (DoDuctsConnect(basevalue,testvalue) == false) continue;                
                    // Check if the start point of the curve is close to the endPoint of the last curve
                    if (DuctUltis.ClosestDucts(basevalue, testvalue) == true)
                    {
                        if (DuctUltis.IsParallelDucts(basevalue, testvalue))
                        {
                            var check = DuctUltis.IsConnected(basevalue, testvalue);
                            values.Add(check);
                        }
                    }
                }
            }
            return values;
        }

        public enum PlaneLineIntersectionResult
        {
            Disjoint = 4,   // 	Both sets are not empty and don't overlap
            Overlap = 8,    //  Both sets are not empty and don't overlap
            Subset = 16     // 	Both sets are not empty and the left set is strict subset of the right.
        }
        public static PlaneLineIntersectionResult IntersectBetweenPlaneAndLine(Plane p, Line l, double tolerance,
                                    out XYZ intersectionPoint, out double parameter)
        {
            //compute the dot prodcut and signed distance 
            double denominator = l.Direction.DotProduct(p.Normal);
            double numerator = (p.Origin - l.GetEndPoint(0)).DotProduct(p.Normal);
            //check if the dot product is almost zero 
            if (Math.Abs(denominator) < tolerance)
            {
                // line is parallel to plane (could be inside or outside the plane)
                if (Math.Abs(numerator) < tolerance)
                {
                    //line is inside the plane
                    intersectionPoint = null;
                    parameter = double.NaN;
                    return PlaneLineIntersectionResult.Subset; //Subset
                }
                else
                {
                    // line is outside the plane                    
                    intersectionPoint = null;
                    parameter = double.NaN;
                    return PlaneLineIntersectionResult.Disjoint; // Disjoint
                }
            }
            else
            {
                // line is intersecting wih plane
                // compute the line paramemer 
                parameter = numerator / denominator;
                intersectionPoint = l.GetEndPoint(0) + parameter * l.Direction;
                return PlaneLineIntersectionResult.Overlap; // overlap
            }
        }
        public static (XYZ, XYZ) LineToMEPCurve(Line l)
        {
            var sta = l.GetEndPoint(0);
            var end = l.GetEndPoint(1);
            return (sta, end); // nothing intersected
        }
        public static bool IsParallelDucts(Duct duct1, Duct duct2)
        {
            // Check if the ducts have any connectors that are close enough to be considered connected
            var connectors1 = duct1.ConnectorManager.Connectors;
            var connectors2 = duct2.ConnectorManager.Connectors;
            foreach (Connector c1 in connectors1)
            {
                var direction1 = c1.CoordinateSystem.BasisZ;

                foreach (Connector c2 in connectors2)
                {
                    var direction2 = c2.CoordinateSystem.BasisZ;
                    if (direction1.IsAlmostEqualTo(direction2) || direction1.IsAlmostEqualTo(direction2.Negate()))
                    {
                        return false; // Ducts are connected
                    }
                }
            }
            return true; // Ducts are not connected
        }
        public static bool ClosestDucts(Duct duct1, Duct duct2)
        {             // Get the connectors of the ducts
            var connectors1 = duct1.ConnectorManager.Connectors;
            var connectors2 = duct2.ConnectorManager.Connectors;
            // Find the two connectors that are closest to each other
            Connector closestConnector1 = null;
            Connector closestConnector2 = null;

            foreach (Connector c1 in connectors1)
            {
                foreach (Connector c2 in connectors2)
                {
                    double distance = c1.Origin.DistanceTo(c2.Origin);
                    if (distance < 2)
                    {
                        closestConnector1 = c1;
                        closestConnector2 = c2;
                        return true; // Ducts are connected
                    }
                }
            }
            return false; // Ducts are not connected
        }
        public static (Connector, Connector) IsConnected(Duct d1, Duct d2)
        {
            // Check if the two connectors are connected
            (Connector, Connector) result = (null, null);
            var connector1 = d1.ConnectorManager.Connectors;
            var connector2 = d2.ConnectorManager.Connectors;
            foreach (Connector c1 in connector1)
            {
                var c1Origin = c1.Origin;
                foreach (Connector c2 in connector2)
                {
                    var c2Origin = c2.Origin;
                    if (c1Origin.IsAlmostEqualTo(c2Origin, 0.001))
                    {
                        result = (c1, c2);
                        break;
                    }
                }
            }

            return result;
        }
        public static (Connector connector, XYZ origin, XYZ direct, double radius) InForConnector(FamilyInstance airTerminal)
        {

            var connectors = airTerminal.MEPModel.ConnectorManager.Connectors;
            (Connector connector, XYZ origin, XYZ direct, double radius) result = (null, null, null, 0);

            foreach (Connector connector in connectors)
            {
                var origin = connector.Origin;
                var direction = connector.CoordinateSystem.BasisZ;
                var radius = connector.Radius;
                var flow = connector.AssignedFlowDirection;
                if (flow == FlowDirectionType.In) continue;
                result = (connector, origin, direction, radius);
                break;
            }
            return result;
        }
        public static XYZ ProjectPointOntoPlane(Plane plane, XYZ point)
        {
            XYZ origin = plane.Origin;
            XYZ normal = plane.Normal.Normalize();

            // Vector from plane origin to the point
            XYZ vector = point - origin;

            // Distance from point to plane along the normal
            double distance = vector.DotProduct(normal);

            // Subtract the normal component to project onto the plane
            XYZ projectedPoint = point - distance * normal;

            return projectedPoint;
        }
    }

}
