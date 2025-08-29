using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using System;

namespace DuctConnection
{
    public class MyISelectionFilter : ISelectionFilter
    {
        private readonly Func<Element, bool> _validateElement;

        public MyISelectionFilter(Func<Element, bool> validateElement)
        {
            _validateElement = validateElement;
        }

        public bool AllowElement(Element element)
        {
            return _validateElement(element);
        }
        public bool AllowReference(Reference refer, XYZ point)
        {
            return false;
        }
    }
    public class SelectionFilter : ISelectionFilter
    {


        public bool AllowElement(Element elem)
        {
            
            return HasConnectorManager(elem);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            // AllowReference is not used in this case, but must be implemented
            
            return true;
        }

        private static bool HasConnectorManager(Element e)
        {
            if (e is MEPCurve mc) return mc.ConnectorManager != null;
            if (e is FamilyInstance fi) return fi.MEPModel?.ConnectorManager != null;
            return false;
        }
    }



}
